#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace StrategyEnv.EditorTools
{
    /// <summary>Автонастройка импорта: нормали, маски (линейные), травяные спрайты, OBJ-модели.</summary>
    public class StrategyEnvPostprocessor : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/StrategyEnv/")) return;
            var ti = (TextureImporter)assetImporter;
            string p = assetPath.ToLowerInvariant();
            string name = Path.GetFileNameWithoutExtension(p);

            if (p.Contains("/textures/"))
            {
                if (name.EndsWith("_normal"))
                {
                    ti.textureType = TextureImporterType.NormalMap;
                }
                else if (name.EndsWith("_mask"))
                {
                    ti.textureType = TextureImporterType.Default;
                    ti.sRGBTexture = false;                 // R metallic, G AO, B height, A smoothness
                    ti.alphaSource = TextureImporterAlphaSource.FromInput;
                }
                else
                {
                    ti.textureType = TextureImporterType.Default;
                    ti.sRGBTexture = true;
                }
                ti.mipmapEnabled = true;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 8;
                ti.maxTextureSize = 2048;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.wrapMode = TextureWrapMode.Repeat;

                if (p.Contains("/detail/"))
                {
                    ti.alphaSource = TextureImporterAlphaSource.FromInput;
                    ti.alphaIsTransparency = true;
                    ti.wrapMode = TextureWrapMode.Clamp;
                    ti.textureCompression = TextureImporterCompression.Compressed;
                }
            }
            else if (p.Contains("/maps/"))
            {
                // данные карты (splat), читаются кодом — без сжатия и без sRGB
                ti.sRGBTexture = false;
                ti.mipmapEnabled = false;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.isReadable = true;
            }
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/StrategyEnv/Models")) return;
            var mi = (ModelImporter)assetImporter;
#if UNITY_2022_2_OR_NEWER
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
#else
            mi.importMaterials = false;
#endif
            mi.globalScale = 1f;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.importBlendShapes = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.isReadable = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.optimizeMeshPolygons = true;
            mi.optimizeMeshVertices = true;
            mi.generateSecondaryUV = false;
        }
    }
}
#endif
