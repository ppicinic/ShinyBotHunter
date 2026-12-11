using Microsoft.Extensions.Options;
using MongoDB.Driver;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
namespace ShinyBotHunter.Scripts
{
    // --- Models ---
    internal record PokemonDex(PokemonDexEntry[] results);
    internal record PokemonDexEntry(string name, string url);
    internal record PokemonSpecies(string name, string url);
    internal record Pokemon(PokemonSpecies species, string name, int id, PokemonSprite sprites, PokemonForm[] forms, LearnedMoves[] moves);
    internal record PokemonSprite(string front_default, string front_shiny, string front_female, string front_shiny_female, SpriteOther? other, SpriteVersions? versions);
    internal record SpriteOther(PokemonSprite? showdown);
    internal record SpriteVersions([property: JsonPropertyName("generation-v")] SpriteGenV? GenerationV);
    internal record SpriteGenV([property: JsonPropertyName("black-white")] SpriteBlackWhite? BlackWhite);
    internal record SpriteBlackWhite(PokemonSprite? animated);
    internal record PokemonForm(string name, string url);
    internal record PokemonFormData(string name, VersionGroup version_group, PokemonSprite sprites);
    internal record VersionGroup(string name, string url);
    internal record MoveLanguageVersion(string name);
    internal record MoveNames(string name, MoveLanguageVersion language);
    internal record DamageClass(string name);
    internal record PokemonMove(string name, int id, MoveNames[] names, DamageClass damage_class);
    internal record LearnedMoves(LearnMove move, MoveVersionGroupDetails[] version_group_details);
    internal record LearnMove(string name, string url);
    internal record MoveVersionGroupDetails(int level_learned_at, MoveLearnMethod move_learn_method, MoveVersionGroup version_group, int? order);
    internal record MoveVersionGroup(string name);
    internal record MoveLearnMethod(string name);
    internal record EvolutionChain(EvolvesTo chain);
    internal record EvolvesTo(EvolvesTo[]? evolves_to, PokemonDexEntry species, EvolutionDetails[] evolution_details);
    internal record EvolutionDetails(EvoTrigger trigger, PokemonFieldName? base_form, PokemonFieldName? region, PokemonFieldName? held_item, int? gender, int? min_happiness, int? min_level, string time_of_day,
                                        int? relative_physical_stats, PokemonFieldName? known_move, PokemonFieldName? party_species, int? min_beauty);
    internal record EvoTrigger(string name);
    internal record EvoChainList(EvoUrl[] results);
    internal record PokemonFieldName(string name, string url);
    internal record EvoUrl(string url);
    internal record ItemList(PokemonFieldName[] results);
    internal record Item(string name, ItemSprites sprites, ItemGameIndex[] game_indices);
    internal record ItemSprites(string? @default);
    internal record ItemGameIndex(int game_index, PokemonFieldName generation);
    public class PokeApiParser
    {
        private string rootSpriteDirectory;
        private string mongoDbUrl;
        private string mongoDbDatabase;

        public PokeApiParser(IOptions<ApplicationSettings> appSettings)
        {
            rootSpriteDirectory = appSettings.Value.SpriteBaseDirectory;
            mongoDbUrl = appSettings.Value.MongoDbUrl;
            mongoDbDatabase = appSettings.Value.MongoDbDatabase;
        }
        public async Task DownloadImageAsync(string url, string filePath)
        {
            if (!File.Exists(filePath))
            {
                using (HttpClient client = new HttpClient())
                {
                    // Get the image bytes from the URL
                    byte[] imageBytes = await client.GetByteArrayAsync(url);

                    // Write the bytes to a local file
                    await File.WriteAllBytesAsync(filePath, imageBytes);
                }
            }
        }

        private async Task DownloadAnimatedAsync(string? url, string folder, string name)
        {
            if (url is not null)
            {
                await DownloadImageAsync(url, $"{rootSpriteDirectory}/Animated/{folder}/{name}.gif");
            }
        }

        // FR-2 and FR-3: the animated GIF for one still, first hit wins. Generations 1 to 5 prefer the
        // black-white pixel animation, 6 to 9 Showdown's. A form with no animation of its own takes its
        // Pokemon's (c) unless Showdown has it under its own name (d). A female-only species, which
        // PokeAPI marks by front_female equal to front_default, takes the ordinary animation as female.
        internal static string? AnimatedSpriteUrl(string form, int speciesId, PokemonSprite own, PokemonSprite? owner, bool shiny, bool female)
        {
            string? Field(PokemonSprite? sprite) => sprite is null ? null : (shiny, female) switch
            {
                (false, false) => sprite.front_default,
                (true, false) => sprite.front_shiny,
                (false, true) => sprite.front_female,
                (true, true) => sprite.front_shiny_female,
            };
            string? Sources(PokemonSprite? sprite)
            {
                string? blackWhite = Field(sprite?.versions?.GenerationV?.BlackWhite?.animated);
                string? showdown = Field(sprite?.other?.showdown);
                return speciesId <= 649 ? blackWhite ?? showdown : showdown ?? blackWhite;
            }

            string? showdownName = ShowdownAniName(form);
            string? url = Sources(own)
                ?? (showdownName is null ? Sources(owner) : null)
                ?? (showdownName is not null && !female ? $"https://play.pokemonshowdown.com/sprites/{(shiny ? "ani-shiny" : "ani")}/{showdownName}.gif" : null);
            if (url is null && female && own.front_female == own.front_default)
            {
                return AnimatedSpriteUrl(form, speciesId, own, owner, shiny, female: false);
            }
            return url;
        }

        // Showdown's ani folder name for the forms PokeAPI has no animation for.
        internal static string? ShowdownAniName(string form)
        {
            if (form == "furfrou-la-reine") return "furfrou-lareine";
            if (form == "maushold-family-of-three") return "maushold";
            string[] parts = form.Split('-');
            if (parts.Length == 5 && parts[0] == "alcremie" && parts[4] == "sweet")
            {
                return parts[3] == "strawberry" ? $"alcremie-{parts[1]}{parts[2]}" : $"alcremie-{parts[1]}{parts[2]}-{parts[3]}";
            }
            return null;
        }

        // FR-2 (e): the forms with no animation in PokeAPI or on Showdown, and their Wikidex Scarlet/Violet
        // model clips (normal, shiny), with the height the GIF is scaled to so it sits with the others.
        internal static readonly Dictionary<string, (string Normal, string Shiny, int Height)> WikidexClips = new()
        {
            ["iron-treads"] = ("Ferrodada EP.gif", "Ferrodada EP variocolor.gif", 70),
            ["iron-bundle"] = ("Ferrosaco EP.gif", "Ferrosaco EP variocolor.gif", 85),
            ["iron-jugulis"] = ("Ferrocuello EP.gif", "Ferrocuello EP variocolor.gif", 110),
            ["iron-leaves"] = ("Ferroverdor EP.gif", "Ferroverdor EP variocolor.gif", 110),
            ["iron-boulder"] = ("Ferromole EP.webm", "Ferromole EP variocolor.webm", 100),
            ["iron-crown"] = ("Ferrotesta EP.webm", "Ferrotesta EP variocolor.webm", 105),
            ["ogerpon"] = ("Ogerpon máscara turquesa EP.webm", "Ogerpon máscara turquesa EP variocolor.webm", 85),
            ["ogerpon-wellspring-mask"] = ("Ogerpon máscara fuente EP.webm", "Ogerpon máscara fuente EP variocolor.webm", 85),
            ["ogerpon-hearthflame-mask"] = ("Ogerpon máscara horno EP.webm", "Ogerpon máscara horno EP variocolor.webm", 85),
            ["ogerpon-cornerstone-mask"] = ("Ogerpon máscara cimiento EP.webm", "Ogerpon máscara cimiento EP variocolor.webm", 85),
            ["pecharunt"] = ("Pecharunt (abierto) EP.webm", "Pecharunt (abierto) EP variocolor.webm", 60),
        };

        // FR-2 (e): converts the Wikidex clips of the table's forms that have no GIF yet with ffmpeg,
        // cropped to the Pokemon over every frame. Without ffmpeg on the PATH it says so and skips.
        private async Task ConvertWikidexClipsAsync(HttpClient client, HashSet<string> femaleFromClip)
        {
            var forms = WikidexClips.Keys
                .Where(form => !File.Exists($"{rootSpriteDirectory}/Animated/Default/{form}.gif") || !File.Exists($"{rootSpriteDirectory}/Animated/Shiny/{form}.gif"))
                .ToList();
            if (forms.Count == 0) return;

            string? ffmpeg = Environment.GetEnvironmentVariable("PATH")!
                .Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(dir => Path.Combine(dir, "ffmpeg.exe"))
                .FirstOrDefault(File.Exists);
            if (ffmpeg is null)
            {
                Console.WriteLine($"ffmpeg not found on the PATH: skipped the Wikidex clips (step e) for: {String.Join(", ", forms)}");
                return;
            }

            // One MediaWiki query for every clip. Wikidex answers with the titles normalized to "Archivo:".
            var titles = forms.SelectMany(form => new[] { WikidexClips[form].Normal, WikidexClips[form].Shiny }).Select(file => $"File:{file}");
            var response = await client.GetFromJsonAsync<JsonElement>(
                $"https://www.wikidex.net/api.php?action=query&prop=imageinfo&iiprop=url&format=json&titles={Uri.EscapeDataString(String.Join("|", titles))}");
            var query = response.GetProperty("query");
            var askedAs = query.GetProperty("normalized").EnumerateArray()
                .ToDictionary(entry => entry.GetProperty("to").GetString()!, entry => entry.GetProperty("from").GetString()!);
            var clipUrls = new Dictionary<string, string>();
            foreach (var page in query.GetProperty("pages").EnumerateObject())
            {
                string title = page.Value.GetProperty("title").GetString()!;
                if (!page.Value.TryGetProperty("imageinfo", out var imageInfo))
                {
                    throw new Exception($"Wikidex has no file {title}");
                }
                clipUrls[askedAs[title]] = imageInfo[0].GetProperty("url").GetString()!;
            }

            async Task<string> RunFfmpegAsync(string form, List<string> arguments)
            {
                var start = new ProcessStartInfo(ffmpeg) { RedirectStandardError = true, UseShellExecute = false };
                start.ArgumentList.Add("-hide_banner");
                arguments.ForEach(start.ArgumentList.Add);
                using var process = Process.Start(start)!;
                string stderr = await process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();
                if (process.ExitCode != 0)
                {
                    throw new Exception($"ffmpeg failed on {form} (exit {process.ExitCode}): {stderr[^Math.Min(500, stderr.Length)..]}");
                }
                return stderr;
            }

            foreach (string form in forms)
            {
                var clip = WikidexClips[form];
                foreach (var (file, folder) in new[] { (clip.Normal, "Default"), (clip.Shiny, "Shiny") })
                {
                    string gif = $"{rootSpriteDirectory}/Animated/{folder}/{form}.gif";
                    if (File.Exists(gif)) continue;
                    string temp = Path.Combine(Path.GetTempPath(), file);
                    await DownloadImageAsync(clipUrls[$"File:{file}"], temp);
                    var input = new List<string>();
                    if (file.EndsWith(".webm"))
                    {
                        // The WebM alpha plane is only decoded by libvpx-vp9.
                        input.AddRange(new[] { "-c:v", "libvpx-vp9" });
                    }
                    input.AddRange(new[] { "-i", temp });

                    string detect = await RunFfmpegAsync(form, [.. input, "-vf", "alphaextract,cropdetect=limit=24:round=2:reset=0", "-f", "null", "-"]);
                    var crops = Regex.Matches(detect, @"crop=(\d+:\d+:\d+:\d+)");
                    if (crops.Count == 0)
                    {
                        throw new Exception($"ffmpeg found no crop for {form}: {detect[^Math.Min(500, detect.Length)..]}");
                    }
                    string crop = crops[^1].Groups[1].Value;
                    await RunFfmpegAsync(form, ["-y", .. input, "-filter_complex",
                        $"crop={crop},fps=20,scale=-2:{clip.Height}:flags=lanczos,split[a][b];[a]palettegen=reserve_transparent=1:max_colors=127[p];[b][p]paletteuse=alpha_threshold=110:dither=none",
                        "-loop", "0", gif]);
                    File.Delete(temp);
                }
                if (femaleFromClip.Contains(form))
                {
                    File.Copy($"{rootSpriteDirectory}/Animated/Default/{form}.gif", $"{rootSpriteDirectory}/Animated/Female_Default/{form}.gif", overwrite: true);
                    File.Copy($"{rootSpriteDirectory}/Animated/Shiny/{form}.gif", $"{rootSpriteDirectory}/Animated/Female_Shiny/{form}.gif", overwrite: true);
                }
            }
        }

        private async Task<Dictionary<int, PokemonMoveMetadata>> ScrapeMovesApiAsync()
        {
            Console.WriteLine("Scraping move metadata...");
            HttpClient client = new HttpClient();
            string baseUri = "https://pokeapi.co/api/v2/move/";
            List<WriteModel<PokemonMoveMetadata>> moves = new List<WriteModel<PokemonMoveMetadata>>();
            Dictionary<int, PokemonMoveMetadata> toReturn = new Dictionary<int, PokemonMoveMetadata>();
            for(int i = 1; i < 920; i++)
            {
                try
                {

                    var move = await client.GetFromJsonAsync<PokemonMove>($"{baseUri}{i}");
                    var filter = Builders<PokemonMoveMetadata>.Filter.Eq(x => x.Id, i);
                    var dbMove = new PokemonMoveMetadata()
                    {
                        Id = i,
                        NameId = move!.name,
                        Name = GetEnglishName(move),
                        DamageClass = move.damage_class.name
                    };
                    toReturn.Add(dbMove.Id, dbMove);
                    moves.Add(new ReplaceOneModel<PokemonMoveMetadata>(filter, dbMove)
                    {
                        IsUpsert = true
                    });
                }
                catch
                {
                    Console.WriteLine($"Failed to parse move: {i}");
                    throw;
                }
            }

            string connectionUri = $"mongodb://{mongoDbUrl}";
            var mongoClient = new MongoClient(connectionUri);
            var database = mongoClient.GetDatabase(mongoDbDatabase);
            var collection = database.GetCollection<PokemonMoveMetadata>("PokemonMoveMetadata");

            await collection.BulkWriteAsync(moves);
            Console.WriteLine("Database updated with move metadata");
            return toReturn;
        }

        private async Task GetEvolutions(Dictionary<string, PokemonMetadata> pokemonMap)
        {
            HttpClient client = new HttpClient();
            string baseUri = "https://pokeapi.co/api/v2/";
            string evoListUri = "evolution-chain?limit=1000";
            var list = await client.GetFromJsonAsync<EvoChainList>(baseUri + evoListUri);
            foreach(var evoUrl in list!.results)
            {
                try
                {
                    var evoData = await client.GetFromJsonAsync<EvolutionChain>(evoUrl.url);
                    if (evoData!.chain.evolution_details.Length > 0)
                    {
                        Console.WriteLine($"{evoUrl.url} has evolution details at root");
                    }
                    ValidateEvoData(evoUrl.url, evoData!.chain, evoData.chain.species.name, pokemonMap);
                }
                catch
                {
                    Console.WriteLine($"Failed at {evoUrl.url}");
                    throw;
                }
            }
        }

        // need gender

        private void ValidateEvoData(string url, EvolvesTo chain, string evolvesFrom, Dictionary<string, PokemonMetadata> pokemonMap)
        {
            // todo evolution details for feebas-milotic.
            var evoDetails = chain.evolution_details.Where(x => x.region is null).ToList();
            if(evoDetails.Count() > 0)
            {
                var details = evoDetails[0];
                if(details.trigger.name == "level-up" && pokemonMap.ContainsKey(evolvesFrom) && pokemonMap.ContainsKey(chain.species.name))
                {
                    EvolutionMetadata evoMetadata = new EvolutionMetadata()
                    {
                        EvolveToId = pokemonMap[chain.species.name].Id,
                        MinLevel = details.min_level,
                        Gender = details.gender is null ? null : details.gender == 2 ? 1 : 2,
                        MinHappiness = details.min_happiness,
                        IsDay = details.time_of_day == "day",
                        IsNight = details.time_of_day == "night",
                        TyrogueValue = details.relative_physical_stats,
                        MinBeauty = details.min_beauty,
                    };
                    if (details.held_item is not null)
                    {
                        evoMetadata.HeldItemId = Int32.Parse(details.held_item.url.Split("/", StringSplitOptions.RemoveEmptyEntries)[^1]);
                    }
                    if(details.known_move is not null)
                    {
                        evoMetadata.KnownMoveId = Int32.Parse(details.known_move.url.Split("/", StringSplitOptions.RemoveEmptyEntries)[^1]);
                    }
                    if (details.party_species is not null)
                    {
                        evoMetadata.PartySpeciesId = Int32.Parse(details.party_species.url.Split("/", StringSplitOptions.RemoveEmptyEntries)[^1]);
                    }
                    var poke = pokemonMap[evolvesFrom];
                    if (!poke.EvolutionDetails.ContainsKey(GameFlavor.HGSS))
                    {
                        poke.EvolutionDetails.Add(GameFlavor.HGSS, new List<EvolutionMetadata>());
                    }
                    poke.EvolutionDetails[GameFlavor.HGSS].Add(evoMetadata);
                }
            }
            if(chain.evolves_to is null)
            {
                return;
            }
            foreach(var evolvesTo in chain.evolves_to)
            {
                ValidateEvoData(url, evolvesTo, chain.species.name, pokemonMap);
            }
        }

        private string GetEnglishName(PokemonMove move)
        {
            foreach(var lang in move.names)
            {
                if(lang.language.name == "en")
                {
                    return lang.name;
                }
            }
            throw new Exception($"no english name for move: {move.id} found");
        }

        public async Task ScrapePokeApi()
        {
            
            var moveData = await ScrapeMovesApiAsync();
            // --- Execution Logic ---
            HttpClient client = new HttpClient();
            string baseUri = "https://pokeapi.co/api/v2/";
            string dexUri = "pokemon?limit=2000";

            Console.WriteLine("Fetching Dex entries...");
            var entries = await client.GetFromJsonAsync<PokemonDex>(baseUri + dexUri);

            if (entries?.results == null) throw new Exception("Failed to retrieve entries.");

            var cache = new Dictionary<string, PokemonMetadata>();
            var metadataList = new List<PokemonMetadata>();
            var spriteCache = new HashSet<string>(){
            "back_default",
            "back_female",
            "back_shiny",
            "back_shiny_female",
            "front_default",
            "front_female",
            "front_shiny",
            "front_shiny_female",
            "other",
            "versions"
        };

            var skipPokemon = new HashSet<string>(){
            "pikachu-starter",
            "eevee-starter",
            "koraidon-limited-build",
            "koraidon-sprinting-build",
            "koraidon-swimming-build",
            "koraidon-gliding-build",
            "miraidon-low-power-mode",
            "miraidon-drive-mode",
            "miraidon-aquatic-mode",
            "miraidon-glide-mode"
        };

            HashSet<string> versions = new HashSet<string>() {
            "gold-silver",
            "firered-leafgreen",
            "emerald",
            "diamond-pearl",
            "platinum",
            "ruby-sapphire"
        };

            HashSet<string> skipForms = new HashSet<string>(){
            "pichu-spiky-eared",
            "mothim-sandy",
            "mothim-trash",
            "mothim-plant",
            "frillish-female",
            "jellicent-female",
            "pyroar-female",
            "xerneas-active",
            "sinistea-antique",
            "polteageist-antique",
            "poltchageist-artisan",
            "sinistcha-masterpiece"
        };

            string[] animatedFolders = { "Default", "Shiny", "Female_Default", "Female_Shiny" };
            foreach (string folder in animatedFolders)
            {
                Directory.CreateDirectory($"{rootSpriteDirectory}/Animated/{folder}");
            }
            // Female-only forms with no animation anywhere but Wikidex: their female GIFs are copied from the clips.
            var femaleFromClip = new HashSet<string>();

            for (int i = 0; i < entries.results.Length; i++)
            {
                string name = entries.results[i].name;
                var pokemon = await client.GetFromJsonAsync<Pokemon>(baseUri + $"pokemon/{name}");

                if (pokemon == null) continue;
                if (pokemon.name.EndsWith("-totem") || (pokemon.name.EndsWith("-meteor") && pokemon.name.StartsWith("minior")) || skipPokemon.Contains(pokemon.name) || pokemon.name.Contains("-mega") || pokemon.name.Contains("-gmax")) { continue; }
                int speciesId = Int32.Parse(pokemon.species.url.Split('/', StringSplitOptions.RemoveEmptyEntries)[^1]);

                if (cache.ContainsKey(pokemon.species.name))
                {
                    if (pokemon.name != "oinkologne-female")
                    {
                        var form = await client.GetFromJsonAsync<PokemonFormData>(pokemon.forms[0].url);

                        cache[pokemon.species.name].Forms.Add(new PokemonFormMetadata()
                        {
                            Name = pokemon.name,
                            Version = form!.version_group.name
                        });
                    }
                }
                else
                {
                    var meta = new PokemonMetadata()
                    {
                        Id = pokemon.id == 10136 ? 774 : pokemon.id,
                        PokeApiName = pokemon.name,
                        PokeApiSpeciesName = pokemon.species.name,
                        PokemonName = PokemonNames.GetName(pokemon.id),
                    };
                    if (pokemon.name == "minior-red")
                    {
                        meta.Forms.Add(new PokemonFormMetadata()
                        {
                            Name = pokemon.name,
                            Version = "sun-moon",
                            HasFemaleForm = false
                        });
                    }
                    foreach (var formSrc in pokemon.forms)
                    {
                        if (!skipForms.Contains(formSrc.name) && formSrc.name != pokemon.name && !formSrc.name.Contains("scatterbug") && !formSrc.name.Contains("spewpa"))
                        {
                            var form = await client.GetFromJsonAsync<PokemonFormData>(formSrc.url);
                            meta.Forms.Add(new PokemonFormMetadata()
                            {
                                Name = form!.name,
                                Version = form.version_group.name,
                                HasFemaleForm = form.sprites.front_female is not null
                            });
                            if (form.sprites.front_female is not null)
                            {
                                Console.WriteLine($"Form {form.name} has a female version");
                            }
                            try
                            {
                                await DownloadImageAsync(form.sprites.front_default, $"{rootSpriteDirectory}/Default/{form.name}.png");
                                await DownloadImageAsync(form.sprites.front_shiny, $"{rootSpriteDirectory}/Shiny/{form.name}.png");
                                await DownloadAnimatedAsync(AnimatedSpriteUrl(form.name, speciesId, form.sprites, pokemon.sprites, shiny: false, female: false), "Default", form.name);
                                await DownloadAnimatedAsync(AnimatedSpriteUrl(form.name, speciesId, form.sprites, pokemon.sprites, shiny: true, female: false), "Shiny", form.name);
                            }
                            catch (Exception)
                            {
                                Console.WriteLine($"Form {form.name} has no sprites");
                                throw;
                            }
                        }
                    }
                    metadataList.Add(meta);
                    if (pokemon.sprites.front_female is not null)
                    {
                        meta.HasFemaleForm = true;
                    }
                    meta.LevelUpMoves.Add(GameFlavor.HGSS, new List<PokemonLevelUpMoveMetadata>());
                    // Move data
                    foreach (var move in pokemon.moves)
                    {
                        foreach (var vg in move.version_group_details)
                        {
                            if (vg.version_group.name == "heartgold-soulsilver" && vg.move_learn_method.name == "level-up")
                            {
                                int id = Int32.Parse(move.move.url.Split('/', StringSplitOptions.RemoveEmptyEntries)[^1]);
                                meta.LevelUpMoves[GameFlavor.HGSS].Add(new PokemonLevelUpMoveMetadata()
                                {
                                    Id = id,
                                    Level = vg.level_learned_at,
                                    Order = vg.order,
                                    Name = moveData[id].Name
                                });
                            }
                        }
                    }
                    try
                    {
                        meta.LevelUpMoves[GameFlavor.HGSS].Sort();
                    }
                    catch
                    {
                        Console.WriteLine($"Error sorting moves for {meta.Id}:{meta.PokemonName}");
                        foreach (var printMove in meta.LevelUpMoves[GameFlavor.HGSS])
                        {
                            Console.WriteLine($"Id: {printMove.Id}, Name: {printMove.Name}, Level: {printMove.Level}, Order: {printMove.Order}");
                        }
                        throw;
                    }
                    cache.Add(pokemon.species.name, meta);
                }
                try
                {

                    if (pokemon.sprites.front_female is not null && pokemon.sprites.front_shiny_female is not null)
                    {
                        await DownloadImageAsync(pokemon.sprites.front_female, $"{rootSpriteDirectory}/Female_Default/{pokemon.name}.png");
                        await DownloadImageAsync(pokemon.sprites.front_shiny_female, $"{rootSpriteDirectory}/Female_Shiny/{pokemon.name}.png");
                        string? femaleUrl = AnimatedSpriteUrl(pokemon.name, speciesId, pokemon.sprites, null, shiny: false, female: true);
                        await DownloadAnimatedAsync(femaleUrl, "Female_Default", pokemon.name);
                        await DownloadAnimatedAsync(AnimatedSpriteUrl(pokemon.name, speciesId, pokemon.sprites, null, shiny: true, female: true), "Female_Shiny", pokemon.name);
                        if (femaleUrl is null && pokemon.sprites.front_female == pokemon.sprites.front_default)
                        {
                            femaleFromClip.Add(pokemon.name);
                        }
                    }
                    if (pokemon.name == "oinkologne-female")
                    {
                        await DownloadImageAsync(pokemon.sprites.front_default, $"{rootSpriteDirectory}/Female_Default/oinkologne-male.png");
                        await DownloadImageAsync(pokemon.sprites.front_shiny, $"{rootSpriteDirectory}/Female_Shiny/oinkologne-male.png");
                        await DownloadAnimatedAsync(AnimatedSpriteUrl(pokemon.name, speciesId, pokemon.sprites, null, shiny: false, female: false), "Female_Default", "oinkologne-male");
                        await DownloadAnimatedAsync(AnimatedSpriteUrl(pokemon.name, speciesId, pokemon.sprites, null, shiny: true, female: false), "Female_Shiny", "oinkologne-male");
                    }
                    else
                    {
                        await DownloadImageAsync(pokemon.sprites.front_default, $"{rootSpriteDirectory}/Default/{pokemon.name}.png");
                        await DownloadImageAsync(pokemon.sprites.front_shiny, $"{rootSpriteDirectory}/Shiny/{pokemon.name}.png");
                        await DownloadAnimatedAsync(AnimatedSpriteUrl(pokemon.name, speciesId, pokemon.sprites, null, shiny: false, female: false), "Default", pokemon.name);
                        await DownloadAnimatedAsync(AnimatedSpriteUrl(pokemon.name, speciesId, pokemon.sprites, null, shiny: true, female: false), "Shiny", pokemon.name);
                    }
                }
                catch (Exception)
                {
                    Console.WriteLine($"{pokemon.name} has no sprites");
                    throw;
                }

                if (i % 100 == 0) Console.WriteLine($"Processed {i} entries...");
            }

            foreach (var val in versions)
            {
                Console.WriteLine(val);
            }


            foreach (var pokemon in metadataList)
            {
                if (pokemon.Id <= 493)
                {
                    var forms = pokemon.Forms.Where(x => versions.Contains(x.Version)).ToList();
                    if (forms.Count() > 1 || pokemon.HasFemaleForm)
                    {
                        Console.WriteLine($"{pokemon.PokemonName} has multiple forms: [{String.Join(", ", forms.Select(x => x.Name))}], Female: {pokemon.HasFemaleForm}");
                    }
                }
            }
            Dictionary<string, PokemonMetadata> pokemonMap = new Dictionary<string, PokemonMetadata>();
            HashSet<string> skipEvolve = new HashSet<string>() 
            {
                "magnezone",
                "glaceon",
                "leafeon",
                "probopass"
            };
            foreach (var pokemon in metadataList)
            {
                if(pokemon.Id <= 493 && !skipEvolve.Contains(pokemon.PokeApiSpeciesName))
                {
                    pokemonMap.Add(pokemon.PokeApiSpeciesName, pokemon);
                }
            }
            await GetEvolutions(pokemonMap);
            // --- MongoDB Save ---
            //TODO use mongodb url
            string connectionUri = $"mongodb://{mongoDbUrl}";
            var mongoClient = new MongoClient(connectionUri);
            var database = mongoClient.GetDatabase(mongoDbDatabase);
            var collection = database.GetCollection<PokemonMetadata>("PokemonMetadata");
            List<WriteModel<PokemonMetadata>> updateList = new List<WriteModel<PokemonMetadata>>();
            foreach(var metadata in metadataList)
            {
                var filter = Builders<PokemonMetadata>.Filter.Eq(x => x.Id, metadata.Id);
                updateList.Add(new ReplaceOneModel<PokemonMetadata>(filter, metadata)
                 {
                     IsUpsert = true
                 });
            }
            await collection.BulkWriteAsync(updateList);
            Console.WriteLine("Saved to MongoDB successfully!");

            await ConvertWikidexClipsAsync(client, femaleFromClip);

            // FR-2a: the stills left without an animation, read from the disk.
            foreach (string folder in animatedFolders)
            {
                var stills = Directory.GetFiles($"{rootSpriteDirectory}/{folder}", "*.png").Select(Path.GetFileNameWithoutExtension).ToList();
                var left = stills.Where(still => !File.Exists($"{rootSpriteDirectory}/Animated/{folder}/{still}.gif")).ToList();
                Console.WriteLine($"Animated/{folder}: {stills.Count - left.Count} of {stills.Count}");
                foreach (string? still in left)
                {
                    Console.WriteLine($"  {still}");
                }
            }
        }

        public async Task ScrapeItemSprites()
        {
            Console.WriteLine("Fetching item sprites...");
            Directory.CreateDirectory($"{rootSpriteDirectory}/Items");
            using var client = new HttpClient();
            var items = await client.GetFromJsonAsync<ItemList>("https://pokeapi.co/api/v2/item?limit=3000");
            if (items?.results == null) throw new Exception("Failed to retrieve items.");

            for (int i = 0; i < items.results.Length; i++)
            {
                if (i % 100 == 0) Console.WriteLine($"Processed {i} items...");
                var entry = items.results[i];
                try
                {
                    var item = (await client.GetFromJsonAsync<Item>(entry.url))!;
                    var gen4 = item.game_indices.FirstOrDefault(x => x.generation.name == "generation-iv");
                    if (gen4 == null) continue;
                    if (item.sprites.@default == null)
                    {
                        Console.WriteLine($"Item {item.name} has no sprite");
                        continue;
                    }
                    await DownloadImageAsync(item.sprites.@default, $"{rootSpriteDirectory}/Items/{gen4.game_index}.png");
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or JsonException)
                {
                    Console.WriteLine($"Item {entry.name} failed: {ex}");
                }
            }
            Console.WriteLine("Item sprites done.");
        }
    }


    // --- Static Helpers ---
    public static class PokemonNames
    {
        public static string GetName(int id)
        {
            if (id == 10136)
            {
                id = 774;
            }
            if (id < Names.Length) return Names[id];
            throw new Exception("Id is incorrect");
        }

        public static readonly string[] Names = new string[]
        {
        "???",           // 0    (unused/invalid)

        // ── Generation 1 ──────────────────────────────────────────────────────
        "Bulbasaur",     // 1
        "Ivysaur",       // 2
        "Venusaur",      // 3
        "Charmander",    // 4
        "Charmeleon",    // 5
        "Charizard",     // 6
        "Squirtle",      // 7
        "Wartortle",     // 8
        "Blastoise",     // 9
        "Caterpie",      // 10
        "Metapod",       // 11
        "Butterfree",    // 12
        "Weedle",        // 13
        "Kakuna",        // 14
        "Beedrill",      // 15
        "Pidgey",        // 16
        "Pidgeotto",     // 17
        "Pidgeot",       // 18
        "Rattata",       // 19
        "Raticate",      // 20
        "Spearow",       // 21
        "Fearow",        // 22
        "Ekans",         // 23
        "Arbok",         // 24
        "Pikachu",       // 25
        "Raichu",        // 26
        "Sandshrew",     // 27
        "Sandslash",     // 28
        "Nidoran♀",      // 29
        "Nidorina",      // 30
        "Nidoqueen",     // 31
        "Nidoran♂",      // 32
        "Nidorino",      // 33
        "Nidoking",      // 34
        "Clefairy",      // 35
        "Clefable",      // 36
        "Vulpix",        // 37
        "Ninetales",     // 38
        "Jigglypuff",    // 39
        "Wigglytuff",    // 40
        "Zubat",         // 41
        "Golbat",        // 42
        "Oddish",        // 43
        "Gloom",         // 44
        "Vileplume",     // 45
        "Paras",         // 46
        "Parasect",      // 47
        "Venonat",       // 48
        "Venomoth",      // 49
        "Diglett",       // 50
        "Dugtrio",       // 51
        "Meowth",        // 52
        "Persian",       // 53
        "Psyduck",       // 54
        "Golduck",       // 55
        "Mankey",        // 56
        "Primeape",      // 57
        "Growlithe",     // 58
        "Arcanine",      // 59
        "Poliwag",       // 60
        "Poliwhirl",     // 61
        "Poliwrath",     // 62
        "Abra",          // 63
        "Kadabra",       // 64
        "Alakazam",      // 65
        "Machop",        // 66
        "Machoke",       // 67
        "Machamp",       // 68
        "Bellsprout",    // 69
        "Weepinbell",    // 70
        "Victreebel",    // 71
        "Tentacool",     // 72
        "Tentacruel",    // 73
        "Geodude",       // 74
        "Graveler",      // 75
        "Golem",         // 76
        "Ponyta",        // 77
        "Rapidash",      // 78
        "Slowpoke",      // 79
        "Slowbro",       // 80
        "Magnemite",     // 81
        "Magneton",      // 82
        "Farfetch'd",    // 83
        "Doduo",         // 84
        "Dodrio",        // 85
        "Seel",          // 86
        "Dewgong",       // 87
        "Grimer",        // 88
        "Muk",           // 89
        "Shellder",      // 90
        "Cloyster",      // 91
        "Gastly",        // 92
        "Haunter",       // 93
        "Gengar",        // 94
        "Onix",          // 95
        "Drowzee",       // 96
        "Hypno",         // 97
        "Krabby",        // 98
        "Kingler",       // 99
        "Voltorb",       // 100
        "Electrode",     // 101
        "Exeggcute",     // 102
        "Exeggutor",     // 103
        "Cubone",        // 104
        "Marowak",       // 105
        "Hitmonlee",     // 106
        "Hitmonchan",    // 107
        "Lickitung",     // 108
        "Koffing",       // 109
        "Weezing",       // 110
        "Rhyhorn",       // 111
        "Rhydon",        // 112
        "Chansey",       // 113
        "Tangela",       // 114
        "Kangaskhan",    // 115
        "Horsea",        // 116
        "Seadra",        // 117
        "Goldeen",       // 118
        "Seaking",       // 119
        "Staryu",        // 120
        "Starmie",       // 121
        "Mr. Mime",      // 122
        "Scyther",       // 123
        "Jynx",          // 124
        "Electabuzz",    // 125
        "Magmar",        // 126
        "Pinsir",        // 127
        "Tauros",        // 128
        "Magikarp",      // 129
        "Gyarados",      // 130
        "Lapras",        // 131
        "Ditto",         // 132
        "Eevee",         // 133
        "Vaporeon",      // 134
        "Jolteon",       // 135
        "Flareon",       // 136
        "Porygon",       // 137
        "Omanyte",       // 138
        "Omastar",       // 139
        "Kabuto",        // 140
        "Kabutops",      // 141
        "Aerodactyl",    // 142
        "Snorlax",       // 143
        "Articuno",      // 144
        "Zapdos",        // 145
        "Moltres",       // 146
        "Dratini",       // 147
        "Dragonair",     // 148
        "Dragonite",     // 149
        "Mewtwo",        // 150
        "Mew",           // 151

        // ── Generation 2 ──────────────────────────────────────────────────────
        "Chikorita",     // 152
        "Bayleef",       // 153
        "Meganium",      // 154
        "Cyndaquil",     // 155
        "Quilava",       // 156
        "Typhlosion",    // 157
        "Totodile",      // 158
        "Croconaw",      // 159
        "Feraligatr",    // 160
        "Sentret",       // 161
        "Furret",        // 162
        "Hoothoot",      // 163
        "Noctowl",       // 164
        "Ledyba",        // 165
        "Ledian",        // 166
        "Spinarak",      // 167
        "Ariados",       // 168
        "Crobat",        // 169
        "Chinchou",      // 170
        "Lanturn",       // 171
        "Pichu",         // 172
        "Cleffa",        // 173
        "Igglybuff",     // 174
        "Togepi",        // 175
        "Togetic",       // 176
        "Natu",          // 177
        "Xatu",          // 178
        "Mareep",        // 179
        "Flaaffy",       // 180
        "Ampharos",      // 181
        "Bellossom",     // 182
        "Marill",        // 183
        "Azumarill",     // 184
        "Sudowoodo",     // 185
        "Politoed",      // 186
        "Hoppip",        // 187
        "Skiploom",      // 188
        "Jumpluff",      // 189
        "Aipom",         // 190
        "Sunkern",       // 191
        "Sunflora",      // 192
        "Yanma",         // 193
        "Wooper",        // 194
        "Quagsire",      // 195
        "Espeon",        // 196
        "Umbreon",       // 197
        "Murkrow",       // 198
        "Slowking",      // 199
        "Misdreavus",    // 200
        "Unown",         // 201
        "Wobbuffet",     // 202
        "Girafarig",     // 203
        "Pineco",        // 204
        "Forretress",    // 205
        "Dunsparce",     // 206
        "Gligar",        // 207
        "Steelix",       // 208
        "Snubbull",      // 209
        "Granbull",      // 210
        "Qwilfish",      // 211
        "Scizor",        // 212
        "Shuckle",       // 213
        "Heracross",     // 214
        "Sneasel",       // 215
        "Teddiursa",     // 216
        "Ursaring",      // 217
        "Slugma",        // 218
        "Magcargo",      // 219
        "Swinub",        // 220
        "Piloswine",     // 221
        "Corsola",       // 222
        "Remoraid",      // 223
        "Octillery",     // 224
        "Delibird",      // 225
        "Mantine",       // 226
        "Skarmory",      // 227
        "Houndour",      // 228
        "Houndoom",      // 229
        "Kingdra",       // 230
        "Phanpy",        // 231
        "Donphan",       // 232
        "Porygon2",      // 233
        "Stantler",      // 234
        "Smeargle",      // 235
        "Tyrogue",       // 236
        "Hitmontop",     // 237
        "Smoochum",      // 238
        "Elekid",        // 239
        "Magby",         // 240
        "Miltank",       // 241
        "Blissey",       // 242
        "Raikou",        // 243
        "Entei",         // 244
        "Suicune",       // 245
        "Larvitar",      // 246
        "Pupitar",       // 247
        "Tyranitar",     // 248
        "Lugia",         // 249
        "Ho-Oh",         // 250
        "Celebi",        // 251

        // ── Generation 3 ──────────────────────────────────────────────────────
        "Treecko",       // 252
        "Grovyle",       // 253
        "Sceptile",      // 254
        "Torchic",       // 255
        "Combusken",     // 256
        "Blaziken",      // 257
        "Mudkip",        // 258
        "Marshtomp",     // 259
        "Swampert",      // 260
        "Poochyena",     // 261
        "Mightyena",     // 262
        "Zigzagoon",     // 263
        "Linoone",       // 264
        "Wurmple",       // 265
        "Silcoon",       // 266
        "Beautifly",     // 267
        "Cascoon",       // 268
        "Dustox",        // 269
        "Lotad",         // 270
        "Lombre",        // 271
        "Ludicolo",      // 272
        "Seedot",        // 273
        "Nuzleaf",       // 274
        "Shiftry",       // 275
        "Taillow",       // 276
        "Swellow",       // 277
        "Wingull",       // 278
        "Pelipper",      // 279
        "Ralts",         // 280
        "Kirlia",        // 281
        "Gardevoir",     // 282
        "Surskit",       // 283
        "Masquerain",    // 284
        "Shroomish",     // 285
        "Breloom",       // 286
        "Slakoth",       // 287
        "Vigoroth",      // 288
        "Slaking",       // 289
        "Nincada",       // 290
        "Ninjask",       // 291
        "Shedinja",      // 292
        "Whismur",       // 293
        "Loudred",       // 294
        "Exploud",       // 295
        "Makuhita",      // 296
        "Hariyama",      // 297
        "Azurill",       // 298
        "Nosepass",      // 299
        "Skitty",        // 300
        "Delcatty",      // 301
        "Sableye",       // 302
        "Mawile",        // 303
        "Aron",          // 304
        "Lairon",        // 305
        "Aggron",        // 306
        "Meditite",      // 307
        "Medicham",      // 308
        "Electrike",     // 309
        "Manectric",     // 310
        "Plusle",        // 311
        "Minun",         // 312
        "Volbeat",       // 313
        "Illumise",      // 314
        "Roselia",       // 315
        "Gulpin",        // 316
        "Swalot",        // 317
        "Carvanha",      // 318
        "Sharpedo",      // 319
        "Wailmer",       // 320
        "Wailord",       // 321
        "Numel",         // 322
        "Camerupt",      // 323
        "Torkoal",       // 324
        "Spoink",        // 325
        "Grumpig",       // 326
        "Spinda",        // 327
        "Trapinch",      // 328
        "Vibrava",       // 329
        "Flygon",        // 330
        "Cacnea",        // 331
        "Cacturne",      // 332
        "Swablu",        // 333
        "Altaria",       // 334
        "Zangoose",      // 335
        "Seviper",       // 336
        "Lunatone",      // 337
        "Solrock",       // 338
        "Barboach",      // 339
        "Whiscash",      // 340
        "Corphish",      // 341
        "Crawdaunt",     // 342
        "Baltoy",        // 343
        "Claydol",       // 344
        "Lileep",        // 345
        "Cradily",       // 346
        "Anorith",       // 347
        "Armaldo",       // 348
        "Feebas",        // 349
        "Milotic",       // 350
        "Castform",      // 351
        "Kecleon",       // 352
        "Shuppet",       // 353
        "Banette",       // 354
        "Duskull",       // 355
        "Dusclops",      // 356
        "Tropius",       // 357
        "Chimecho",      // 358
        "Absol",         // 359
        "Wynaut",        // 360
        "Snorunt",       // 361
        "Glalie",        // 362
        "Spheal",        // 363
        "Sealeo",        // 364
        "Walrein",       // 365
        "Clamperl",      // 366
        "Huntail",       // 367
        "Gorebyss",      // 368
        "Relicanth",     // 369
        "Luvdisc",       // 370
        "Bagon",         // 371
        "Shelgon",       // 372
        "Salamence",     // 373
        "Beldum",        // 374
        "Metang",        // 375
        "Metagross",     // 376
        "Regirock",      // 377
        "Regice",        // 378
        "Registeel",     // 379
        "Latias",        // 380
        "Latios",        // 381
        "Kyogre",        // 382
        "Groudon",       // 383
        "Rayquaza",      // 384
        "Jirachi",       // 385
        "Deoxys",        // 386

        // ── Generation 4 ──────────────────────────────────────────────────────
        "Turtwig",       // 387
        "Grotle",        // 388
        "Torterra",      // 389
        "Chimchar",      // 390
        "Monferno",      // 391
        "Infernape",     // 392
        "Piplup",        // 393
        "Prinplup",      // 394
        "Empoleon",      // 395
        "Starly",        // 396
        "Staravia",      // 397
        "Staraptor",     // 398
        "Bidoof",        // 399
        "Bibarel",       // 400
        "Kricketot",     // 401
        "Kricketune",    // 402
        "Shinx",         // 403
        "Luxio",         // 404
        "Luxray",        // 405
        "Budew",         // 406
        "Roserade",      // 407
        "Cranidos",      // 408
        "Rampardos",     // 409
        "Shieldon",      // 410
        "Bastiodon",     // 411
        "Burmy",         // 412
        "Wormadam",      // 413
        "Mothim",        // 414
        "Combee",        // 415
        "Vespiquen",     // 416
        "Pachirisu",     // 417
        "Buizel",        // 418
        "Floatzel",      // 419
        "Cherubi",       // 420
        "Cherrim",       // 421
        "Shellos",       // 422
        "Gastrodon",     // 423
        "Ambipom",       // 424
        "Drifloon",      // 425
        "Drifblim",      // 426
        "Buneary",       // 427
        "Lopunny",       // 428
        "Mismagius",     // 429
        "Honchkrow",     // 430
        "Glameow",       // 431
        "Purugly",       // 432
        "Chingling",     // 433
        "Stunky",        // 434
        "Skuntank",      // 435
        "Bronzor",       // 436
        "Bronzong",      // 437
        "Bonsly",        // 438
        "Mime Jr.",      // 439
        "Happiny",       // 440
        "Chatot",        // 441
        "Spiritomb",     // 442
        "Gible",         // 443
        "Gabite",        // 444
        "Garchomp",      // 445
        "Munchlax",      // 446
        "Riolu",         // 447
        "Lucario",       // 448
        "Hippopotas",    // 449
        "Hippowdon",     // 450
        "Skorupi",       // 451
        "Drapion",       // 452
        "Croagunk",      // 453
        "Toxicroak",     // 454
        "Carnivine",     // 455
        "Finneon",       // 456
        "Lumineon",      // 457
        "Mantyke",       // 458
        "Snover",        // 459
        "Abomasnow",     // 460
        "Weavile",       // 461
        "Magnezone",     // 462
        "Lickilicky",    // 463
        "Rhyperior",     // 464
        "Tangrowth",     // 465
        "Electivire",    // 466
        "Magmortar",     // 467
        "Togekiss",      // 468
        "Yanmega",       // 469
        "Leafeon",       // 470
        "Glaceon",       // 471
        "Gliscor",       // 472
        "Mamoswine",     // 473
        "Porygon-Z",     // 474
        "Gallade",       // 475
        "Probopass",     // 476
        "Dusknoir",      // 477
        "Froslass",      // 478
        "Rotom",         // 479
        "Uxie",          // 480
        "Mesprit",       // 481
        "Azelf",         // 482
        "Dialga",        // 483
        "Palkia",        // 484
        "Heatran",       // 485
        "Regigigas",     // 486
        "Giratina",      // 487
        "Cresselia",     // 488
        "Phione",        // 489
        "Manaphy",       // 490
        "Darkrai",       // 491
        "Shaymin",       // 492
        "Arceus",        // 493

        // ── Generation 5 ──────────────────────────────────────────────────────
        "Victini",       // 494
        "Snivy",         // 495
        "Servine",       // 496
        "Serperior",     // 497
        "Tepig",         // 498
        "Pignite",       // 499
        "Emboar",        // 500
        "Oshawott",      // 501
        "Dewott",        // 502
        "Samurott",      // 503
        "Patrat",        // 504
        "Watchog",       // 505
        "Lillipup",      // 506
        "Herdier",       // 507
        "Stoutland",     // 508
        "Purrloin",      // 509
        "Liepard",       // 510
        "Pansage",       // 511
        "Simisage",      // 512
        "Pansear",       // 513
        "Simisear",      // 514
        "Panpour",       // 515
        "Simipour",      // 516
        "Munna",         // 517
        "Musharna",      // 518
        "Pidove",        // 519
        "Tranquill",     // 520
        "Unfezant",      // 521
        "Blitzle",       // 522
        "Zebstrika",     // 523
        "Roggenrola",    // 524
        "Boldore",       // 525
        "Gigalith",      // 526
        "Woobat",        // 527
        "Swoobat",       // 528
        "Drilbur",       // 529
        "Excadrill",     // 530
        "Audino",        // 531
        "Timburr",       // 532
        "Gurdurr",       // 533
        "Conkeldurr",    // 534
        "Tympole",       // 535
        "Palpitoad",     // 536
        "Seismitoad",    // 537
        "Throh",         // 538
        "Sawk",          // 539
        "Sewaddle",      // 540
        "Swadloon",      // 541
        "Leavanny",      // 542
        "Venipede",      // 543
        "Whirlipede",    // 544
        "Scolipede",     // 545
        "Cottonee",      // 546
        "Whimsicott",    // 547
        "Petilil",       // 548
        "Lilligant",     // 549
        "Basculin",      // 550
        "Sandile",       // 551
        "Krokorok",      // 552
        "Krookodile",    // 553
        "Darumaka",      // 554
        "Darmanitan",    // 555
        "Maractus",      // 556
        "Dwebble",       // 557
        "Crustle",       // 558
        "Scraggy",       // 559
        "Scrafty",       // 560
        "Sigilyph",      // 561
        "Yamask",        // 562
        "Cofagrigus",    // 563
        "Tirtouga",      // 564
        "Carracosta",    // 565
        "Archen",        // 566
        "Archeops",      // 567
        "Trubbish",      // 568
        "Garbodor",      // 569
        "Zorua",         // 570
        "Zoroark",       // 571
        "Minccino",      // 572
        "Cinccino",      // 573
        "Gothita",       // 574
        "Gothorita",     // 575
        "Gothitelle",    // 576
        "Solosis",       // 577
        "Duosion",       // 578
        "Reuniclus",     // 579
        "Ducklett",      // 580
        "Swanna",        // 581
        "Vanillite",     // 582
        "Vanillish",     // 583
        "Vanilluxe",     // 584
        "Deerling",      // 585
        "Sawsbuck",      // 586
        "Emolga",        // 587
        "Karrablast",    // 588
        "Escavalier",    // 589
        "Foongus",       // 590
        "Amoonguss",     // 591
        "Frillish",      // 592
        "Jellicent",     // 593
        "Alomomola",     // 594
        "Joltik",        // 595
        "Galvantula",    // 596
        "Ferroseed",     // 597
        "Ferrothorn",    // 598
        "Klink",         // 599
        "Klang",         // 600
        "Klinklang",     // 601
        "Tynamo",        // 602
        "Eelektrik",     // 603
        "Eelektross",    // 604
        "Elgyem",        // 605
        "Beheeyem",      // 606
        "Litwick",       // 607
        "Lampent",       // 608
        "Chandelure",    // 609
        "Axew",          // 610
        "Fraxure",       // 611
        "Haxorus",       // 612
        "Cubchoo",       // 613
        "Beartic",       // 614
        "Cryogonal",     // 615
        "Shelmet",       // 616
        "Accelgor",      // 617
        "Stunfisk",      // 618
        "Mienfoo",       // 619
        "Mienshao",      // 620
        "Druddigon",     // 621
        "Golett",        // 622
        "Golurk",        // 623
        "Pawniard",      // 624
        "Bisharp",       // 625
        "Bouffalant",    // 626
        "Rufflet",       // 627
        "Braviary",      // 628
        "Vullaby",       // 629
        "Mandibuzz",     // 630
        "Heatmor",       // 631
        "Durant",        // 632
        "Deino",         // 633
        "Zweilous",      // 634
        "Hydreigon",     // 635
        "Larvesta",      // 636
        "Volcarona",     // 637
        "Cobalion",      // 638
        "Terrakion",     // 639
        "Virizion",      // 640
        "Tornadus",      // 641
        "Thundurus",     // 642
        "Reshiram",      // 643
        "Zekrom",        // 644
        "Landorus",      // 645
        "Kyurem",        // 646
        "Keldeo",        // 647
        "Meloetta",      // 648
        "Genesect",      // 649

        // ── Generation 6 ──────────────────────────────────────────────────────
        "Chespin",       // 650
        "Quilladin",     // 651
        "Chesnaught",    // 652
        "Fennekin",      // 653
        "Braixen",       // 654
        "Delphox",       // 655
        "Froakie",       // 656
        "Frogadier",     // 657
        "Greninja",      // 658
        "Bunnelby",      // 659
        "Diggersby",     // 660
        "Fletchling",    // 661
        "Fletchinder",   // 662
        "Talonflame",    // 663
        "Scatterbug",    // 664
        "Spewpa",        // 665
        "Vivillon",      // 666
        "Litleo",        // 667
        "Pyroar",        // 668
        "Flabébé",       // 669
        "Floette",       // 670
        "Florges",       // 671
        "Skiddo",        // 672
        "Gogoat",        // 673
        "Pancham",       // 674
        "Pangoro",       // 675
        "Furfrou",       // 676
        "Espurr",        // 677
        "Meowstic",      // 678
        "Honedge",       // 679
        "Doublade",      // 680
        "Aegislash",     // 681
        "Spritzee",      // 682
        "Aromatisse",    // 683
        "Swirlix",       // 684
        "Slurpuff",      // 685
        "Inkay",         // 686
        "Malamar",       // 687
        "Binacle",       // 688
        "Barbaracle",    // 689
        "Skrelp",        // 690
        "Dragalge",      // 691
        "Clauncher",     // 692
        "Clawitzer",     // 693
        "Helioptile",    // 694
        "Heliolisk",     // 695
        "Tyrunt",        // 696
        "Tyrantrum",     // 697
        "Amaura",        // 698
        "Aurorus",       // 699
        "Sylveon",       // 700
        "Hawlucha",      // 701
        "Dedenne",       // 702
        "Carbink",       // 703
        "Goomy",         // 704
        "Sliggoo",       // 705
        "Goodra",        // 706
        "Klefki",        // 707
        "Phantump",      // 708
        "Trevenant",     // 709
        "Pumpkaboo",     // 710
        "Gourgeist",     // 711
        "Bergmite",      // 712
        "Avalugg",       // 713
        "Noibat",        // 714
        "Noivern",       // 715
        "Xerneas",       // 716
        "Yveltal",       // 717
        "Zygarde",       // 718
        "Diancie",       // 719
        "Hoopa",         // 720
        "Volcanion",     // 721

        // ── Generation 7 ──────────────────────────────────────────────────────
        "Rowlet",        // 722
        "Dartrix",       // 723
        "Decidueye",     // 724
        "Litten",        // 725
        "Torracat",      // 726
        "Incineroar",    // 727
        "Popplio",       // 728
        "Brionne",       // 729
        "Primarina",     // 730
        "Pikipek",       // 731
        "Trumbeak",      // 732
        "Toucannon",     // 733
        "Yungoos",       // 734
        "Gumshoos",      // 735
        "Grubbin",       // 736
        "Charjabug",     // 737
        "Vikavolt",      // 738
        "Crabrawler",    // 739
        "Crabominable",  // 740
        "Oricorio",      // 741
        "Cutiefly",      // 742
        "Ribombee",      // 743
        "Rockruff",      // 744
        "Lycanroc",      // 745
        "Wishiwashi",    // 746
        "Mareanie",      // 747
        "Toxapex",       // 748
        "Mudbray",       // 749
        "Mudsdale",      // 750
        "Dewpider",      // 751
        "Araquanid",     // 752
        "Fomantis",      // 753
        "Lurantis",      // 754
        "Morelull",      // 755
        "Shiinotic",     // 756
        "Salandit",      // 757
        "Salazzle",      // 758
        "Stufful",       // 759
        "Bewear",        // 760
        "Bounsweet",     // 761
        "Steenee",       // 762
        "Tsareena",      // 763
        "Comfey",        // 764
        "Oranguru",      // 765
        "Passimian",     // 766
        "Wimpod",        // 767
        "Golisopod",     // 768
        "Sandygast",     // 769
        "Palossand",     // 770
        "Pyukumuku",     // 771
        "Type: Null",    // 772
        "Silvally",      // 773
        "Minior",        // 774
        "Komala",        // 775
        "Turtonator",    // 776
        "Togedemaru",    // 777
        "Mimikyu",       // 778
        "Bruxish",       // 779
        "Drampa",        // 780
        "Dhelmise",      // 781
        "Jangmo-o",      // 782
        "Hakamo-o",      // 783
        "Kommo-o",       // 784
        "Tapu Koko",     // 785
        "Tapu Lele",     // 786
        "Tapu Bulu",     // 787
        "Tapu Fini",     // 788
        "Cosmog",        // 789
        "Cosmoem",       // 790
        "Solgaleo",      // 791
        "Lunala",        // 792
        "Nihilego",      // 793
        "Buzzwole",      // 794
        "Pheromosa",     // 795
        "Xurkitree",     // 796
        "Celesteela",    // 797
        "Kartana",       // 798
        "Guzzlord",      // 799
        "Necrozma",      // 800
        "Magearna",      // 801
        "Marshadow",     // 802
        "Poipole",       // 803
        "Naganadel",     // 804
        "Stakataka",     // 805
        "Blacephalon",   // 806
        "Zeraora",       // 807
        "Meltan",        // 808
        "Melmetal",      // 809

        // ── Generation 8 ──────────────────────────────────────────────────────
        "Grookey",       // 810
        "Thwackey",      // 811
        "Rillaboom",     // 812
        "Scorbunny",     // 813
        "Raboot",        // 814
        "Cinderace",     // 815
        "Sobble",        // 816
        "Drizzile",      // 817
        "Inteleon",      // 818
        "Skwovet",       // 819
        "Greedent",      // 820
        "Rookidee",      // 821
        "Corvisquire",   // 822
        "Corviknight",   // 823
        "Blipbug",       // 824
        "Dottler",       // 825
        "Orbeetle",      // 826
        "Nickit",        // 827
        "Thievul",       // 828
        "Gossifleur",    // 829
        "Eldegoss",      // 830
        "Wooloo",        // 831
        "Dubwool",       // 832
        "Chewtle",       // 833
        "Drednaw",       // 834
        "Yamper",        // 835
        "Boltund",       // 836
        "Rolycoly",      // 837
        "Carkol",        // 838
        "Coalossal",     // 839
        "Applin",        // 840
        "Flapple",       // 841
        "Appletun",      // 842
        "Silicobra",     // 843
        "Sandaconda",    // 844
        "Cramorant",     // 845
        "Arrokuda",      // 846
        "Barraskewda",   // 847
        "Toxel",         // 848
        "Toxtricity",    // 849
        "Sizzlipede",    // 850
        "Centiskorch",   // 851
        "Clobbopus",     // 852
        "Grapploct",     // 853
        "Sinistea",      // 854
        "Polteageist",   // 855
        "Hatenna",       // 856
        "Hattrem",       // 857
        "Hatterene",     // 858
        "Impidimp",      // 859
        "Morgrem",       // 860
        "Grimmsnarl",    // 861
        "Obstagoon",     // 862
        "Perrserker",    // 863
        "Cursola",       // 864
        "Sirfetch'd",    // 865
        "Mr. Rime",      // 866
        "Runerigus",     // 867
        "Milcery",       // 868
        "Alcremie",      // 869
        "Falinks",       // 870
        "Pincurchin",    // 871
        "Snom",          // 872
        "Frosmoth",      // 873
        "Stonjourner",   // 874
        "Eiscue",        // 875
        "Indeedee",      // 876
        "Morpeko",       // 877
        "Cufant",        // 878
        "Copperajah",    // 879
        "Dracozolt",     // 880
        "Arctozolt",     // 881
        "Dracovish",     // 882
        "Arctovish",     // 883
        "Duraludon",     // 884
        "Dreepy",        // 885
        "Drakloak",      // 886
        "Dragapult",     // 887
        "Zacian",        // 888
        "Zamazenta",     // 889
        "Eternatus",     // 890
        "Kubfu",         // 891
        "Urshifu",       // 892
        "Zarude",        // 893
        "Regieleki",     // 894
        "Regidrago",     // 895
        "Glastrier",     // 896
        "Spectrier",     // 897
        "Calyrex",       // 898
        "Wyrdeer",       // 899
        "Kleavor",       // 900
        "Ursaluna",      // 901
        "Basculegion",   // 902
        "Sneasler",      // 903
        "Overqwil",      // 904
        "Enamorus",      // 905

        // ── Generation 9 ──────────────────────────────────────────────────────
        "Sprigatito",    // 906
        "Floragato",     // 907
        "Meowscarada",   // 908
        "Fuecoco",       // 909
        "Crocalor",      // 910
        "Skeledirge",    // 911
        "Quaxly",        // 912
        "Quaxwell",      // 913
        "Quaquaval",     // 914
        "Lechonk",       // 915
        "Oinkologne",    // 916
        "Tarountula",    // 917
        "Spidops",       // 918
        "Nymble",        // 919
        "Lokix",         // 920
        "Pawmi",         // 921
        "Pawmo",         // 922
        "Pawmot",        // 923
        "Tandemaus",     // 924
        "Maushold",      // 925
        "Fidough",       // 926
        "Dachsbun",      // 927
        "Smoliv",        // 928
        "Dolliv",        // 929
        "Arboliva",      // 930
        "Squawkabilly",  // 931
        "Nacli",         // 932
        "Naclstack",     // 933
        "Garganacl",     // 934
        "Charcadet",     // 935
        "Armarouge",     // 936
        "Ceruledge",     // 937
        "Tadbulb",       // 938
        "Bellibolt",     // 939
        "Wattrel",       // 940
        "Kilowattrel",   // 941
        "Maschiff",      // 942
        "Mabosstiff",    // 943
        "Shroodle",      // 944
        "Grafaiai",      // 945
        "Bramblin",      // 946
        "Brambleghast",  // 947
        "Toedscool",     // 948
        "Toedscruel",    // 949
        "Klawf",         // 950
        "Capsakid",      // 951
        "Scovillain",    // 952
        "Rellor",        // 953
        "Rabsca",        // 954
        "Flittle",       // 955
        "Espathra",      // 956
        "Tinkatink",     // 957
        "Tinkatuff",     // 958
        "Tinkaton",      // 959
        "Wiglett",       // 960
        "Wugtrio",       // 961
        "Bombirdier",    // 962
        "Finizen",       // 963
        "Palafin",       // 964
        "Varoom",        // 965
        "Revavroom",     // 966
        "Cyclizar",      // 967
        "Orthworm",      // 968
        "Glimmet",       // 969
        "Glimmora",      // 970
        "Greavard",      // 971
        "Houndstone",    // 972
        "Flamigo",       // 973
        "Cetoddle",      // 974
        "Cetitan",       // 975
        "Veluza",        // 976
        "Dondozo",       // 977
        "Tatsugiri",     // 978
        "Annihilape",    // 979
        "Clodsire",      // 980
        "Farigiraf",     // 981
        "Dudunsparce",   // 982
        "Kingambit",     // 983
        "Great Tusk",    // 984
        "Scream Tail",   // 985
        "Brute Bonnet",  // 986
        "Flutter Mane",  // 987
        "Slither Wing",  // 988
        "Sandy Shocks",  // 989
        "Iron Treads",   // 990
        "Iron Bundle",   // 991
        "Iron Hands",    // 992
        "Iron Jugulis",  // 993
        "Iron Moth",     // 994
        "Iron Thorns",   // 995
        "Frigibax",      // 996
        "Arctibax",      // 997
        "Baxcalibur",    // 998
        "Gimmighoul",    // 999
        "Gholdengo",     // 1000
        "Wo-Chien",      // 1001
        "Chien-Pao",     // 1002
        "Ting-Lu",       // 1003
        "Chi-Yu",        // 1004
        "Roaring Moon",  // 1005
        "Iron Valiant",  // 1006
        "Koraidon",      // 1007
        "Miraidon",      // 1008
        "Walking Wake",  // 1009
        "Iron Leaves",   // 1010
        "Dipplin",       // 1011
        "Poltchageist",  // 1012
        "Sinistcha",     // 1013
        "Okidogi",       // 1014
        "Munkidori",     // 1015
        "Fezandipiti",   // 1016
        "Ogerpon",       // 1017
        "Archaludon",    // 1018
        "Hydrapple",     // 1019
        "Gouging Fire",  // 1020
        "Raging Bolt",   // 1021
        "Iron Boulder",  // 1022
        "Iron Crown",    // 1023
        "Terapagos",     // 1024
        "Pecharunt",     // 1025
        };

    }
}