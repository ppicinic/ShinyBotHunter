using Newtonsoft.Json;
using System.IO.Compression;

namespace ShinyBotHunter.Pathfinding
{
    public class Node 
    {
        public short Id { get; set; }
        public int MapId { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public bool IsPokemonCenter { get; set; }
        public List<Edge> Edges { get; set; } = new List<Edge>();
    }
    public class Edge
    {
        public short FromNodeId { get; set; }
        public short ToNodeId { get; set; }
        public Node ToNode { get; set; } = null!;
        public int CapabilityMask { get; set; }
        public int Cost { get; set; }
    }
    public class GraphService
    {
        private Dictionary<short, Node> nodes = new Dictionary<short, Node>();
        private Dictionary<int, List<Node>> maps = new Dictionary<int, List<Node>>(); 
        private Dictionary<int, MapLookup> mapLookup = new Dictionary<int, MapLookup>();

        public GraphService(string directory, bool withMapsWithoutNodes = false)
        {
            LoadGraph(directory);
            if (withMapsWithoutNodes)
            {
                foreach (var lookup in mapLookup.Values)
                {
                    maps.TryAdd(lookup.BotMapId, new List<Node>());
                }
            }
        }
        internal GraphService() { }
        private void LoadGraph(string directory)
        {
            Console.WriteLine("Load graphs");
            using (FileStream compressedFileStream = new FileStream(Path.Combine(directory, "graph.bin"), FileMode.Open, FileAccess.Read))
            using (GZipStream decompressor = new GZipStream(compressedFileStream, CompressionMode.Decompress))
            using (BinaryReader reader = new BinaryReader(decompressor))
            {
                int nodeCount = reader.ReadInt32();
                for(int i = 0; i < nodeCount; i++)
                {
                    
                    short id = reader.ReadInt16();
                    short mapId = reader.ReadInt16();
                    short x = reader.ReadInt16();
                    short y = reader.ReadInt16();
                    bool isCenter = reader.ReadBoolean();
                    var node = new Node()
                    {
                        Id = id,
                        MapId = mapId,
                        X = x,
                        Y = y,
                        IsPokemonCenter = isCenter
                    };
                    nodes.Add(node.Id, node);
                    if (!maps.ContainsKey(node.MapId))
                    {
                        maps.Add(node.MapId, new List<Node>());
                    }
                    maps[node.MapId].Add(node);
                }
                int edgeCount = reader.ReadInt32();
                for(int i = 0; i < edgeCount; i++)
                {
                    short fromId = reader.ReadInt16();
                    short toId = reader.ReadInt16();
                    int capability = reader.ReadInt32();
                    int cost = reader.ReadInt32();
                    Node fromNode = nodes[fromId];
                    Node toNode = nodes[toId];
                    Edge edge = new Edge()
                    {
                        FromNodeId = fromId,
                        ToNodeId = toId,
                        ToNode = toNode,
                        CapabilityMask = capability,
                        Cost = cost
                    };
                    fromNode.Edges.Add(edge);
                }
            }
            mapLookup = JsonConvert.DeserializeObject<Dictionary<int, MapLookup>>(File.ReadAllText(Path.Combine(directory, "mapreverselookup.json")))!;
        }

        public bool HasNodes(int mapId) => mapLookup.TryGetValue(mapId, out var lookup) && maps.TryGetValue(lookup.BotMapId, out _);

        public List<Node> GetNodesFromMap(int mapId, bool isInternalId = false)
        {
            if (isInternalId)
            {
                return maps[mapId];
            }
            else
            {
                return maps[mapLookup[mapId].BotMapId];
            }
        }
    }
}
