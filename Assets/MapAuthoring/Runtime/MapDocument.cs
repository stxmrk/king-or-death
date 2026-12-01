using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEngine;

namespace KingOrDeath.Mapping {
    public enum CastleOccupant { Player, Bot }
    [Serializable] public sealed class MapObjectData {
        public string instanceId, assetId;
        public Vector3 position;
        public float yaw, scale = 1, groundOffset;
        // -1 is scenery. Each starting castle owns exactly one numbered participant slot.
        public int castleSlot = -1;
        public CastleOccupant occupant;
    }
    // The scenario of a map: briefing text, the player's start and how hard the bots raid.
    [Serializable] public sealed class MapSettings {
        public string description = "";
        public int wood = 200, stone = 100, food = 150;
        [Tooltip("The player's keep comes with workers, swordsmen and archers.")]
        public bool troops = true;
        [Tooltip("0 easy, 1 normal, 2 hard, 3 custom (the values below as set).")]
        public int difficulty = 1;
        [Tooltip("First raid after this many seconds; 0: bots never raid, they only guard.")]
        public float raidStart = 240;
        public float raidInterval = 150;
        public int raidSize = 4, raidGrowth = 2, guards = 6;

        public static readonly (float start, float interval, int size, int growth, int guards)[] Presets = {
            (420, 210, 3, 1, 4), (240, 150, 4, 2, 6), (150, 110, 6, 3, 9),
        };

        public void Use(int preset) {
            difficulty = preset;
            if (preset < 0 || preset >= Presets.Length) return;
            (raidStart, raidInterval, raidSize, raidGrowth, guards) = Presets[preset];
        }

        // Files are user data: keep every value in range instead of trusting it.
        public void Clamp() {
            description = (description ?? "").Length > 1000 ? description.Substring(0, 1000) : description ?? "";
            wood = Mathf.Clamp(wood, 0, 10000);
            stone = Mathf.Clamp(stone, 0, 10000);
            food = Mathf.Clamp(food, 0, 10000);
            difficulty = Mathf.Clamp(difficulty, 0, 3);
            raidStart = float.IsFinite(raidStart) && raidStart > 0 ? Mathf.Clamp(raidStart, 30, 3600) : 0;
            raidInterval = float.IsFinite(raidInterval) ? Mathf.Clamp(raidInterval, 30, 1200) : 150;
            raidSize = Mathf.Clamp(raidSize, 1, 30);
            raidGrowth = Mathf.Clamp(raidGrowth, 0, 10);
            guards = Mathf.Clamp(guards, 0, 30);
        }
    }
    [Serializable] public sealed class MapDocument {
        public int version = 1, heightResolution = 257, alphaResolution = 256;

        // Large maps get twice the detail: 513 heights (2 m at 1024 m) instead of 257 (4 m).
        public static int HeightResolutionFor(float metres) => metres >= 512 ? 513 : 257;
        public static bool KnownResolution(int heights, int alpha) => heights == 257 && alpha == 256 || heights == 513 && alpha == 512;
        public string id = Guid.NewGuid().ToString("N"), title = "Новая карта", savedUtc;
        public Vector3 size = new Vector3(256,128,256);
        public float waterLevel = 4;
        public string[] layerIds;
        public MapObjectData[] objects = new MapObjectData[0];
        public MapSettings settings = new MapSettings();
        public MapScript script = new MapScript();
        [NonSerialized] public float[] heights, splats;

        public void Validate(RuntimeMapCatalog catalog) {
            if (settings == null) settings = new MapSettings(); // maps saved before scenarios
            settings.Clamp();
            if (version != 1 || !Guid.TryParseExact(id, "N", out _)) throw new InvalidDataException("Неизвестный формат карты");
            if (string.IsNullOrWhiteSpace(title) || title.Length > 80) throw new InvalidDataException("Название карты: 1–80 символов");
            if (!KnownResolution(heightResolution, alphaResolution) || !Finite(size.x) || !Finite(size.y) || !Finite(size.z) || size.x < 64 || size.x > 1024 || size.z < 64 || size.z > 1024 || size.y != 128 || !Finite(waterLevel) || waterLevel < 0 || waterLevel > 128) throw new InvalidDataException("Недопустимый размер карты");
            if (script == null) script = new MapScript(); // maps saved before triggers
            script.Clamp(size);
            if (layerIds == null || layerIds.Length < 5 || layerIds.Length > 32 || layerIds.Distinct().Count() != layerIds.Length || layerIds.Any(id => !catalog.layers.Any(l => l.name == id))) throw new InvalidDataException("Не найдены слои ландшафта");
            if (heights == null || heights.Length != heightResolution * heightResolution || heights.Any(v => !Finite(v) || v < 0 || v > 1)) throw new InvalidDataException("Повреждён рельеф");
            if (splats == null || splats.Length != alphaResolution * alphaResolution * layerIds.Length || splats.Any(v => !Finite(v) || v < 0 || v > 1)) throw new InvalidDataException("Повреждены текстуры");
            for (int p = 0; p < splats.Length; p += layerIds.Length) { float sum = 0; for (int i = 0; i < layerIds.Length; i++) sum += splats[p+i]; if (Mathf.Abs(sum-1) > layerIds.Length/255f+.001f) throw new InvalidDataException("Неверная смесь текстур"); }
            if (objects == null || objects.Length > 12000 || objects.Any(o => o == null) || objects.Select(o => o.instanceId).Distinct().Count() != objects.Length) throw new InvalidDataException("Повреждён список объектов");
            foreach (var o in objects) {
                var item = catalog.Find(o.assetId);
                if (item == null || string.IsNullOrEmpty(o.instanceId) || !Finite(o.position.x) || !Finite(o.position.y) || !Finite(o.position.z) || o.position.x < 0 || o.position.x > size.x || o.position.z < 0 || o.position.z > size.z || !Finite(o.yaw) || !Finite(o.scale) || o.scale < .2f || o.scale > 3 || !Finite(o.groundOffset) || Mathf.Abs(o.groundOffset)>5) throw new InvalidDataException("Неизвестный или повреждённый объект");
                if (item.castle != (o.castleSlot >= 0) || o.castleSlot < -1 || o.castleSlot > 7 || !Enum.IsDefined(typeof(CastleOccupant),o.occupant)) throw new InvalidDataException("Неверное стартовое место замка");
            }
            var castles = objects.Where(o => o.castleSlot >= 0).ToArray();
            if (castles.Select(o=>o.castleSlot).Distinct().Count()!=castles.Length || castles.Count(o=>o.occupant==CastleOccupant.Player)>1) throw new InvalidDataException("Повторяются места замков или игроки");
        }
        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        public string SlotSummary() { var slots = objects.Where(o=>o.castleSlot>=0).OrderBy(o=>o.castleSlot).ToArray(); return slots.Length==0 ? "Стартовые замки ещё не установлены" : string.Join(" · ",slots.Select(o=>$"{o.castleSlot+1}: {(o.occupant==CastleOccupant.Player?"игрок":"бот")}")); }
    }
    public static class MapStorage {
        public static string Folder => Path.Combine(Application.persistentDataPath,"UserMaps");
        public static string PathFor(string folder,string id) { if(!Guid.TryParseExact(id,"N",out _))throw new InvalidDataException("Некорректное имя файла");return Path.Combine(folder,id+".kodmap"); }
        // fast: undo snapshots, taken on every click, trade file size for speed.
        public static byte[] Encode(MapDocument map,RuntimeMapCatalog catalog,bool fast=false) {
            if(!fast)map.Validate(catalog); // snapshots come from the editor's own terrain; Decode validates on undo
            using(var memory=new MemoryStream()) {
                using(var zip=new GZipStream(memory,fast?System.IO.Compression.CompressionLevel.Fastest:System.IO.Compression.CompressionLevel.Optimal,true)) using(var writer=new BinaryWriter(zip)) {
                    writer.Write(0x4b4f4431);var json=System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(map));writer.Write(json.Length);writer.Write(json);
                    writer.Write(map.heights.Length);writer.Write(Bytes(map.heights));
                    writer.Write(map.splats.Length);writer.Write(Bytes(map.splats));
                }return memory.ToArray();
            }
        }
        // Whole arrays at once (little-endian floats, the same bytes BinaryWriter wrote one by one before).
        static byte[] Bytes(float[] values){var b=new byte[values.Length*sizeof(float)];Buffer.BlockCopy(values,0,b,0,b.Length);return b;}
        static float[] Floats(BinaryReader reader,int count){var b=reader.ReadBytes(count*sizeof(float));if(b.Length!=count*sizeof(float))throw new EndOfStreamException();var values=new float[count];Buffer.BlockCopy(b,0,values,0,b.Length);return values;}
        public static MapDocument Decode(byte[] bytes,RuntimeMapCatalog catalog) {
            if(bytes.Length>64*1024*1024)throw new InvalidDataException("Файл карты слишком велик");
            using(var memory=new MemoryStream(bytes))using(var zip=new GZipStream(memory,CompressionMode.Decompress))using(var reader=new BinaryReader(zip)) {
                if(reader.ReadInt32()!=0x4b4f4431)throw new InvalidDataException("Это не карта KING OR DEATH");
                int length=reader.ReadInt32();if(length<1||length>8*1024*1024)throw new InvalidDataException("Повреждён заголовок");
                var json=reader.ReadBytes(length);if(json.Length!=length)throw new EndOfStreamException();
                var map=JsonUtility.FromJson<MapDocument>(System.Text.Encoding.UTF8.GetString(json));
                if(map==null||!MapDocument.KnownResolution(map.heightResolution,map.alphaResolution)||map.layerIds==null||map.layerIds.Length<5||map.layerIds.Length>32)throw new InvalidDataException("Недопустимое разрешение карты");
                int count=reader.ReadInt32();if(count!=map.heightResolution*map.heightResolution)throw new InvalidDataException("Повреждён рельеф");map.heights=Floats(reader,count);
                count=reader.ReadInt32();if(count!=map.alphaResolution*map.alphaResolution*map.layerIds.Length)throw new InvalidDataException("Повреждена смесь");map.splats=Floats(reader,count);
                if(reader.Read()!=-1)throw new InvalidDataException("Лишние данные карты");map.Validate(catalog);return map;
            }
        }
        public static void Save(MapDocument map,RuntimeMapCatalog catalog,string folder=null) {
            folder=folder??Folder;Directory.CreateDirectory(folder);map.savedUtc=DateTime.UtcNow.ToString("O");
            var bytes=Encode(map,catalog);var path=PathFor(folder,map.id);var temp=path+".tmp";
            try { using(var stream=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None)) {stream.Write(bytes,0,bytes.Length);stream.Flush(true);} Decode(File.ReadAllBytes(temp),catalog);if(File.Exists(path))File.Replace(temp,path,path+".bak");else File.Move(temp,path); }
            finally {if(File.Exists(temp))File.Delete(temp);}
        }
        public static MapDocument Load(string path,RuntimeMapCatalog catalog) { var info=new FileInfo(path);if(info.Length>64*1024*1024)throw new InvalidDataException("Файл слишком велик");return Decode(File.ReadAllBytes(path),catalog); }
    }
}
