using System;
using System.IO;
using UnityEngine;
using UnityEditor;
namespace KingOrDeath.Mapping.Editor {
    public sealed class Update2TextureImporter:AssetPostprocessor {
        void OnPreprocessTexture(){
            if(!assetPath.StartsWith("Assets/StrategyEnvUpdate2/Textures/"))return;
            var t=(TextureImporter)assetImporter;bool normal=assetPath.EndsWith("_normal.png");
            t.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            t.sRGBTexture=!normal&&!assetPath.EndsWith("_mask.png");t.maxTextureSize=2048;t.wrapMode=TextureWrapMode.Repeat;
            t.mipmapEnabled=true;t.anisoLevel=8;t.filterMode=FilterMode.Trilinear;t.textureCompression=TextureImporterCompression.CompressedHQ;
        }
    }
    public static class Update2Importer {
        public const string Root="Assets/StrategyEnvUpdate2";
        public static TerrainLayer Layer(string name)=>AssetDatabase.LoadAssetAtPath<TerrainLayer>(Root+"/TerrainLayers/"+name+".terrainlayer");
        public static void Build(){
            Directory.CreateDirectory(Root+"/TerrainLayers");AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach(string name in new[]{"grass_green_painted","grass_golden","cobblestone"}){
                string sub=name=="cobblestone"?"Cobblestone/cobblestone/":"Ground/"+name+"/";
                string prefix=Root+"/Textures/"+sub+name;
                var color=AssetDatabase.LoadAssetAtPath<Texture2D>(prefix+"_albedo.jpg");
                var normal=AssetDatabase.LoadAssetAtPath<Texture2D>(prefix+"_normal.png");
                var mask=AssetDatabase.LoadAssetAtPath<Texture2D>(prefix+"_mask.png");
                if(!color||!normal||!mask)throw new Exception("Incomplete Update2 PBR set: "+name);
                var layer=Layer(name);if(!layer){layer=new TerrainLayer();AssetDatabase.CreateAsset(layer,Root+"/TerrainLayers/"+name+".terrainlayer");}
                layer.diffuseTexture=color;layer.normalMapTexture=normal;layer.maskMapTexture=mask;layer.tileSize=Vector2.one*(name=="cobblestone"?3:10);layer.normalScale=1;layer.metallic=0;layer.smoothness=0;EditorUtility.SetDirty(layer);
            }AssetDatabase.SaveAssets();Debug.Log("UPDATE2 PBR IMPORT VERIFIED: three complete layers");
        }
    }
}
