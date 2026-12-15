using Microsoft.Extensions.Options;
using MongoDB.Driver;
using ShinyBotHunter.GameIdentity;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ShinyBotHunter.Pokedex;
namespace ShinyBotHunter.Generators
{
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
                    byte[] imageBytes = await client.GetByteArrayAsync(url);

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

        // A female-only species (PokeAPI: front_female equals front_default) takes the ordinary animation as female.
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

        private void ValidateEvoData(string url, EvolvesTo chain, string evolvesFrom, Dictionary<string, PokemonMetadata> pokemonMap)
        {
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
        "???",

        "Bulbasaur",
        "Ivysaur",
        "Venusaur",
        "Charmander",
        "Charmeleon",
        "Charizard",
        "Squirtle",
        "Wartortle",
        "Blastoise",
        "Caterpie",
        "Metapod",
        "Butterfree",
        "Weedle",
        "Kakuna",
        "Beedrill",
        "Pidgey",
        "Pidgeotto",
        "Pidgeot",
        "Rattata",
        "Raticate",
        "Spearow",
        "Fearow",
        "Ekans",
        "Arbok",
        "Pikachu",
        "Raichu",
        "Sandshrew",
        "Sandslash",
        "Nidoran♀",
        "Nidorina",
        "Nidoqueen",
        "Nidoran♂",
        "Nidorino",
        "Nidoking",
        "Clefairy",
        "Clefable",
        "Vulpix",
        "Ninetales",
        "Jigglypuff",
        "Wigglytuff",
        "Zubat",
        "Golbat",
        "Oddish",
        "Gloom",
        "Vileplume",
        "Paras",
        "Parasect",
        "Venonat",
        "Venomoth",
        "Diglett",
        "Dugtrio",
        "Meowth",
        "Persian",
        "Psyduck",
        "Golduck",
        "Mankey",
        "Primeape",
        "Growlithe",
        "Arcanine",
        "Poliwag",
        "Poliwhirl",
        "Poliwrath",
        "Abra",
        "Kadabra",
        "Alakazam",
        "Machop",
        "Machoke",
        "Machamp",
        "Bellsprout",
        "Weepinbell",
        "Victreebel",
        "Tentacool",
        "Tentacruel",
        "Geodude",
        "Graveler",
        "Golem",
        "Ponyta",
        "Rapidash",
        "Slowpoke",
        "Slowbro",
        "Magnemite",
        "Magneton",
        "Farfetch'd",
        "Doduo",
        "Dodrio",
        "Seel",
        "Dewgong",
        "Grimer",
        "Muk",
        "Shellder",
        "Cloyster",
        "Gastly",
        "Haunter",
        "Gengar",
        "Onix",
        "Drowzee",
        "Hypno",
        "Krabby",
        "Kingler",
        "Voltorb",
        "Electrode",
        "Exeggcute",
        "Exeggutor",
        "Cubone",
        "Marowak",
        "Hitmonlee",
        "Hitmonchan",
        "Lickitung",
        "Koffing",
        "Weezing",
        "Rhyhorn",
        "Rhydon",
        "Chansey",
        "Tangela",
        "Kangaskhan",
        "Horsea",
        "Seadra",
        "Goldeen",
        "Seaking",
        "Staryu",
        "Starmie",
        "Mr. Mime",
        "Scyther",
        "Jynx",
        "Electabuzz",
        "Magmar",
        "Pinsir",
        "Tauros",
        "Magikarp",
        "Gyarados",
        "Lapras",
        "Ditto",
        "Eevee",
        "Vaporeon",
        "Jolteon",
        "Flareon",
        "Porygon",
        "Omanyte",
        "Omastar",
        "Kabuto",
        "Kabutops",
        "Aerodactyl",
        "Snorlax",
        "Articuno",
        "Zapdos",
        "Moltres",
        "Dratini",
        "Dragonair",
        "Dragonite",
        "Mewtwo",
        "Mew",

        "Chikorita",
        "Bayleef",
        "Meganium",
        "Cyndaquil",
        "Quilava",
        "Typhlosion",
        "Totodile",
        "Croconaw",
        "Feraligatr",
        "Sentret",
        "Furret",
        "Hoothoot",
        "Noctowl",
        "Ledyba",
        "Ledian",
        "Spinarak",
        "Ariados",
        "Crobat",
        "Chinchou",
        "Lanturn",
        "Pichu",
        "Cleffa",
        "Igglybuff",
        "Togepi",
        "Togetic",
        "Natu",
        "Xatu",
        "Mareep",
        "Flaaffy",
        "Ampharos",
        "Bellossom",
        "Marill",
        "Azumarill",
        "Sudowoodo",
        "Politoed",
        "Hoppip",
        "Skiploom",
        "Jumpluff",
        "Aipom",
        "Sunkern",
        "Sunflora",
        "Yanma",
        "Wooper",
        "Quagsire",
        "Espeon",
        "Umbreon",
        "Murkrow",
        "Slowking",
        "Misdreavus",
        "Unown",
        "Wobbuffet",
        "Girafarig",
        "Pineco",
        "Forretress",
        "Dunsparce",
        "Gligar",
        "Steelix",
        "Snubbull",
        "Granbull",
        "Qwilfish",
        "Scizor",
        "Shuckle",
        "Heracross",
        "Sneasel",
        "Teddiursa",
        "Ursaring",
        "Slugma",
        "Magcargo",
        "Swinub",
        "Piloswine",
        "Corsola",
        "Remoraid",
        "Octillery",
        "Delibird",
        "Mantine",
        "Skarmory",
        "Houndour",
        "Houndoom",
        "Kingdra",
        "Phanpy",
        "Donphan",
        "Porygon2",
        "Stantler",
        "Smeargle",
        "Tyrogue",
        "Hitmontop",
        "Smoochum",
        "Elekid",
        "Magby",
        "Miltank",
        "Blissey",
        "Raikou",
        "Entei",
        "Suicune",
        "Larvitar",
        "Pupitar",
        "Tyranitar",
        "Lugia",
        "Ho-Oh",
        "Celebi",

        "Treecko",
        "Grovyle",
        "Sceptile",
        "Torchic",
        "Combusken",
        "Blaziken",
        "Mudkip",
        "Marshtomp",
        "Swampert",
        "Poochyena",
        "Mightyena",
        "Zigzagoon",
        "Linoone",
        "Wurmple",
        "Silcoon",
        "Beautifly",
        "Cascoon",
        "Dustox",
        "Lotad",
        "Lombre",
        "Ludicolo",
        "Seedot",
        "Nuzleaf",
        "Shiftry",
        "Taillow",
        "Swellow",
        "Wingull",
        "Pelipper",
        "Ralts",
        "Kirlia",
        "Gardevoir",
        "Surskit",
        "Masquerain",
        "Shroomish",
        "Breloom",
        "Slakoth",
        "Vigoroth",
        "Slaking",
        "Nincada",
        "Ninjask",
        "Shedinja",
        "Whismur",
        "Loudred",
        "Exploud",
        "Makuhita",
        "Hariyama",
        "Azurill",
        "Nosepass",
        "Skitty",
        "Delcatty",
        "Sableye",
        "Mawile",
        "Aron",
        "Lairon",
        "Aggron",
        "Meditite",
        "Medicham",
        "Electrike",
        "Manectric",
        "Plusle",
        "Minun",
        "Volbeat",
        "Illumise",
        "Roselia",
        "Gulpin",
        "Swalot",
        "Carvanha",
        "Sharpedo",
        "Wailmer",
        "Wailord",
        "Numel",
        "Camerupt",
        "Torkoal",
        "Spoink",
        "Grumpig",
        "Spinda",
        "Trapinch",
        "Vibrava",
        "Flygon",
        "Cacnea",
        "Cacturne",
        "Swablu",
        "Altaria",
        "Zangoose",
        "Seviper",
        "Lunatone",
        "Solrock",
        "Barboach",
        "Whiscash",
        "Corphish",
        "Crawdaunt",
        "Baltoy",
        "Claydol",
        "Lileep",
        "Cradily",
        "Anorith",
        "Armaldo",
        "Feebas",
        "Milotic",
        "Castform",
        "Kecleon",
        "Shuppet",
        "Banette",
        "Duskull",
        "Dusclops",
        "Tropius",
        "Chimecho",
        "Absol",
        "Wynaut",
        "Snorunt",
        "Glalie",
        "Spheal",
        "Sealeo",
        "Walrein",
        "Clamperl",
        "Huntail",
        "Gorebyss",
        "Relicanth",
        "Luvdisc",
        "Bagon",
        "Shelgon",
        "Salamence",
        "Beldum",
        "Metang",
        "Metagross",
        "Regirock",
        "Regice",
        "Registeel",
        "Latias",
        "Latios",
        "Kyogre",
        "Groudon",
        "Rayquaza",
        "Jirachi",
        "Deoxys",

        "Turtwig",
        "Grotle",
        "Torterra",
        "Chimchar",
        "Monferno",
        "Infernape",
        "Piplup",
        "Prinplup",
        "Empoleon",
        "Starly",
        "Staravia",
        "Staraptor",
        "Bidoof",
        "Bibarel",
        "Kricketot",
        "Kricketune",
        "Shinx",
        "Luxio",
        "Luxray",
        "Budew",
        "Roserade",
        "Cranidos",
        "Rampardos",
        "Shieldon",
        "Bastiodon",
        "Burmy",
        "Wormadam",
        "Mothim",
        "Combee",
        "Vespiquen",
        "Pachirisu",
        "Buizel",
        "Floatzel",
        "Cherubi",
        "Cherrim",
        "Shellos",
        "Gastrodon",
        "Ambipom",
        "Drifloon",
        "Drifblim",
        "Buneary",
        "Lopunny",
        "Mismagius",
        "Honchkrow",
        "Glameow",
        "Purugly",
        "Chingling",
        "Stunky",
        "Skuntank",
        "Bronzor",
        "Bronzong",
        "Bonsly",
        "Mime Jr.",
        "Happiny",
        "Chatot",
        "Spiritomb",
        "Gible",
        "Gabite",
        "Garchomp",
        "Munchlax",
        "Riolu",
        "Lucario",
        "Hippopotas",
        "Hippowdon",
        "Skorupi",
        "Drapion",
        "Croagunk",
        "Toxicroak",
        "Carnivine",
        "Finneon",
        "Lumineon",
        "Mantyke",
        "Snover",
        "Abomasnow",
        "Weavile",
        "Magnezone",
        "Lickilicky",
        "Rhyperior",
        "Tangrowth",
        "Electivire",
        "Magmortar",
        "Togekiss",
        "Yanmega",
        "Leafeon",
        "Glaceon",
        "Gliscor",
        "Mamoswine",
        "Porygon-Z",
        "Gallade",
        "Probopass",
        "Dusknoir",
        "Froslass",
        "Rotom",
        "Uxie",
        "Mesprit",
        "Azelf",
        "Dialga",
        "Palkia",
        "Heatran",
        "Regigigas",
        "Giratina",
        "Cresselia",
        "Phione",
        "Manaphy",
        "Darkrai",
        "Shaymin",
        "Arceus",

        "Victini",
        "Snivy",
        "Servine",
        "Serperior",
        "Tepig",
        "Pignite",
        "Emboar",
        "Oshawott",
        "Dewott",
        "Samurott",
        "Patrat",
        "Watchog",
        "Lillipup",
        "Herdier",
        "Stoutland",
        "Purrloin",
        "Liepard",
        "Pansage",
        "Simisage",
        "Pansear",
        "Simisear",
        "Panpour",
        "Simipour",
        "Munna",
        "Musharna",
        "Pidove",
        "Tranquill",
        "Unfezant",
        "Blitzle",
        "Zebstrika",
        "Roggenrola",
        "Boldore",
        "Gigalith",
        "Woobat",
        "Swoobat",
        "Drilbur",
        "Excadrill",
        "Audino",
        "Timburr",
        "Gurdurr",
        "Conkeldurr",
        "Tympole",
        "Palpitoad",
        "Seismitoad",
        "Throh",
        "Sawk",
        "Sewaddle",
        "Swadloon",
        "Leavanny",
        "Venipede",
        "Whirlipede",
        "Scolipede",
        "Cottonee",
        "Whimsicott",
        "Petilil",
        "Lilligant",
        "Basculin",
        "Sandile",
        "Krokorok",
        "Krookodile",
        "Darumaka",
        "Darmanitan",
        "Maractus",
        "Dwebble",
        "Crustle",
        "Scraggy",
        "Scrafty",
        "Sigilyph",
        "Yamask",
        "Cofagrigus",
        "Tirtouga",
        "Carracosta",
        "Archen",
        "Archeops",
        "Trubbish",
        "Garbodor",
        "Zorua",
        "Zoroark",
        "Minccino",
        "Cinccino",
        "Gothita",
        "Gothorita",
        "Gothitelle",
        "Solosis",
        "Duosion",
        "Reuniclus",
        "Ducklett",
        "Swanna",
        "Vanillite",
        "Vanillish",
        "Vanilluxe",
        "Deerling",
        "Sawsbuck",
        "Emolga",
        "Karrablast",
        "Escavalier",
        "Foongus",
        "Amoonguss",
        "Frillish",
        "Jellicent",
        "Alomomola",
        "Joltik",
        "Galvantula",
        "Ferroseed",
        "Ferrothorn",
        "Klink",
        "Klang",
        "Klinklang",
        "Tynamo",
        "Eelektrik",
        "Eelektross",
        "Elgyem",
        "Beheeyem",
        "Litwick",
        "Lampent",
        "Chandelure",
        "Axew",
        "Fraxure",
        "Haxorus",
        "Cubchoo",
        "Beartic",
        "Cryogonal",
        "Shelmet",
        "Accelgor",
        "Stunfisk",
        "Mienfoo",
        "Mienshao",
        "Druddigon",
        "Golett",
        "Golurk",
        "Pawniard",
        "Bisharp",
        "Bouffalant",
        "Rufflet",
        "Braviary",
        "Vullaby",
        "Mandibuzz",
        "Heatmor",
        "Durant",
        "Deino",
        "Zweilous",
        "Hydreigon",
        "Larvesta",
        "Volcarona",
        "Cobalion",
        "Terrakion",
        "Virizion",
        "Tornadus",
        "Thundurus",
        "Reshiram",
        "Zekrom",
        "Landorus",
        "Kyurem",
        "Keldeo",
        "Meloetta",
        "Genesect",

        "Chespin",
        "Quilladin",
        "Chesnaught",
        "Fennekin",
        "Braixen",
        "Delphox",
        "Froakie",
        "Frogadier",
        "Greninja",
        "Bunnelby",
        "Diggersby",
        "Fletchling",
        "Fletchinder",
        "Talonflame",
        "Scatterbug",
        "Spewpa",
        "Vivillon",
        "Litleo",
        "Pyroar",
        "Flabébé",
        "Floette",
        "Florges",
        "Skiddo",
        "Gogoat",
        "Pancham",
        "Pangoro",
        "Furfrou",
        "Espurr",
        "Meowstic",
        "Honedge",
        "Doublade",
        "Aegislash",
        "Spritzee",
        "Aromatisse",
        "Swirlix",
        "Slurpuff",
        "Inkay",
        "Malamar",
        "Binacle",
        "Barbaracle",
        "Skrelp",
        "Dragalge",
        "Clauncher",
        "Clawitzer",
        "Helioptile",
        "Heliolisk",
        "Tyrunt",
        "Tyrantrum",
        "Amaura",
        "Aurorus",
        "Sylveon",
        "Hawlucha",
        "Dedenne",
        "Carbink",
        "Goomy",
        "Sliggoo",
        "Goodra",
        "Klefki",
        "Phantump",
        "Trevenant",
        "Pumpkaboo",
        "Gourgeist",
        "Bergmite",
        "Avalugg",
        "Noibat",
        "Noivern",
        "Xerneas",
        "Yveltal",
        "Zygarde",
        "Diancie",
        "Hoopa",
        "Volcanion",

        "Rowlet",
        "Dartrix",
        "Decidueye",
        "Litten",
        "Torracat",
        "Incineroar",
        "Popplio",
        "Brionne",
        "Primarina",
        "Pikipek",
        "Trumbeak",
        "Toucannon",
        "Yungoos",
        "Gumshoos",
        "Grubbin",
        "Charjabug",
        "Vikavolt",
        "Crabrawler",
        "Crabominable",
        "Oricorio",
        "Cutiefly",
        "Ribombee",
        "Rockruff",
        "Lycanroc",
        "Wishiwashi",
        "Mareanie",
        "Toxapex",
        "Mudbray",
        "Mudsdale",
        "Dewpider",
        "Araquanid",
        "Fomantis",
        "Lurantis",
        "Morelull",
        "Shiinotic",
        "Salandit",
        "Salazzle",
        "Stufful",
        "Bewear",
        "Bounsweet",
        "Steenee",
        "Tsareena",
        "Comfey",
        "Oranguru",
        "Passimian",
        "Wimpod",
        "Golisopod",
        "Sandygast",
        "Palossand",
        "Pyukumuku",
        "Type: Null",
        "Silvally",
        "Minior",
        "Komala",
        "Turtonator",
        "Togedemaru",
        "Mimikyu",
        "Bruxish",
        "Drampa",
        "Dhelmise",
        "Jangmo-o",
        "Hakamo-o",
        "Kommo-o",
        "Tapu Koko",
        "Tapu Lele",
        "Tapu Bulu",
        "Tapu Fini",
        "Cosmog",
        "Cosmoem",
        "Solgaleo",
        "Lunala",
        "Nihilego",
        "Buzzwole",
        "Pheromosa",
        "Xurkitree",
        "Celesteela",
        "Kartana",
        "Guzzlord",
        "Necrozma",
        "Magearna",
        "Marshadow",
        "Poipole",
        "Naganadel",
        "Stakataka",
        "Blacephalon",
        "Zeraora",
        "Meltan",
        "Melmetal",

        "Grookey",
        "Thwackey",
        "Rillaboom",
        "Scorbunny",
        "Raboot",
        "Cinderace",
        "Sobble",
        "Drizzile",
        "Inteleon",
        "Skwovet",
        "Greedent",
        "Rookidee",
        "Corvisquire",
        "Corviknight",
        "Blipbug",
        "Dottler",
        "Orbeetle",
        "Nickit",
        "Thievul",
        "Gossifleur",
        "Eldegoss",
        "Wooloo",
        "Dubwool",
        "Chewtle",
        "Drednaw",
        "Yamper",
        "Boltund",
        "Rolycoly",
        "Carkol",
        "Coalossal",
        "Applin",
        "Flapple",
        "Appletun",
        "Silicobra",
        "Sandaconda",
        "Cramorant",
        "Arrokuda",
        "Barraskewda",
        "Toxel",
        "Toxtricity",
        "Sizzlipede",
        "Centiskorch",
        "Clobbopus",
        "Grapploct",
        "Sinistea",
        "Polteageist",
        "Hatenna",
        "Hattrem",
        "Hatterene",
        "Impidimp",
        "Morgrem",
        "Grimmsnarl",
        "Obstagoon",
        "Perrserker",
        "Cursola",
        "Sirfetch'd",
        "Mr. Rime",
        "Runerigus",
        "Milcery",
        "Alcremie",
        "Falinks",
        "Pincurchin",
        "Snom",
        "Frosmoth",
        "Stonjourner",
        "Eiscue",
        "Indeedee",
        "Morpeko",
        "Cufant",
        "Copperajah",
        "Dracozolt",
        "Arctozolt",
        "Dracovish",
        "Arctovish",
        "Duraludon",
        "Dreepy",
        "Drakloak",
        "Dragapult",
        "Zacian",
        "Zamazenta",
        "Eternatus",
        "Kubfu",
        "Urshifu",
        "Zarude",
        "Regieleki",
        "Regidrago",
        "Glastrier",
        "Spectrier",
        "Calyrex",
        "Wyrdeer",
        "Kleavor",
        "Ursaluna",
        "Basculegion",
        "Sneasler",
        "Overqwil",
        "Enamorus",

        "Sprigatito",
        "Floragato",
        "Meowscarada",
        "Fuecoco",
        "Crocalor",
        "Skeledirge",
        "Quaxly",
        "Quaxwell",
        "Quaquaval",
        "Lechonk",
        "Oinkologne",
        "Tarountula",
        "Spidops",
        "Nymble",
        "Lokix",
        "Pawmi",
        "Pawmo",
        "Pawmot",
        "Tandemaus",
        "Maushold",
        "Fidough",
        "Dachsbun",
        "Smoliv",
        "Dolliv",
        "Arboliva",
        "Squawkabilly",
        "Nacli",
        "Naclstack",
        "Garganacl",
        "Charcadet",
        "Armarouge",
        "Ceruledge",
        "Tadbulb",
        "Bellibolt",
        "Wattrel",
        "Kilowattrel",
        "Maschiff",
        "Mabosstiff",
        "Shroodle",
        "Grafaiai",
        "Bramblin",
        "Brambleghast",
        "Toedscool",
        "Toedscruel",
        "Klawf",
        "Capsakid",
        "Scovillain",
        "Rellor",
        "Rabsca",
        "Flittle",
        "Espathra",
        "Tinkatink",
        "Tinkatuff",
        "Tinkaton",
        "Wiglett",
        "Wugtrio",
        "Bombirdier",
        "Finizen",
        "Palafin",
        "Varoom",
        "Revavroom",
        "Cyclizar",
        "Orthworm",
        "Glimmet",
        "Glimmora",
        "Greavard",
        "Houndstone",
        "Flamigo",
        "Cetoddle",
        "Cetitan",
        "Veluza",
        "Dondozo",
        "Tatsugiri",
        "Annihilape",
        "Clodsire",
        "Farigiraf",
        "Dudunsparce",
        "Kingambit",
        "Great Tusk",
        "Scream Tail",
        "Brute Bonnet",
        "Flutter Mane",
        "Slither Wing",
        "Sandy Shocks",
        "Iron Treads",
        "Iron Bundle",
        "Iron Hands",
        "Iron Jugulis",
        "Iron Moth",
        "Iron Thorns",
        "Frigibax",
        "Arctibax",
        "Baxcalibur",
        "Gimmighoul",
        "Gholdengo",
        "Wo-Chien",
        "Chien-Pao",
        "Ting-Lu",
        "Chi-Yu",
        "Roaring Moon",
        "Iron Valiant",
        "Koraidon",
        "Miraidon",
        "Walking Wake",
        "Iron Leaves",
        "Dipplin",
        "Poltchageist",
        "Sinistcha",
        "Okidogi",
        "Munkidori",
        "Fezandipiti",
        "Ogerpon",
        "Archaludon",
        "Hydrapple",
        "Gouging Fire",
        "Raging Bolt",
        "Iron Boulder",
        "Iron Crown",
        "Terapagos",
        "Pecharunt",
        };

    }
}