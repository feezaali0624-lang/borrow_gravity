using UnityEditor;
using UnityEngine;

namespace BorrowGravity.Chapter2.EditorTools
{
    /// <summary>
    /// Import rules for Chapter 2 assets:
    ///  - Env/*.fbx (station exported from Blender): metre scale, no cameras/lights, and every Empty's custom
    ///    properties (type, level, kind, ...) become a <see cref="Ch2Marker"/> component.
    ///  - Character/*.fbx (astronaut): rig kept (Generic), no animation clips needed.
    /// </summary>
    public class Ch2ImportPostprocessor : AssetPostprocessor
    {
        public const string Root = "Assets/BorrowedGravity/Chapter2";
        bool IsEnv => assetPath.StartsWith(Root + "/Env/") || assetPath.StartsWith(Root + "/Weapons/");
        bool IsCharacter => assetPath.StartsWith(Root + "/Character/");

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root + "/Sky/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.wrapModeU = TextureWrapMode.Repeat;
            ti.wrapModeV = TextureWrapMode.Clamp;
            ti.mipmapEnabled = false;
            ti.maxTextureSize = 4096;            // 6k source, 4k is plenty for a skybox (and phones)
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.sRGBTexture = true;
        }

        void OnPreprocessModel()
        {
            if (!(IsEnv || IsCharacter)) return;
            var mi = (ModelImporter)assetImporter;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importVisibility = true;
            mi.useFileScale = true;
            mi.globalScale = 1f;
            mi.bakeAxisConversion = true;
            if (IsEnv)
            {
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
                // markers are read at build time; robot meshes are read at run time (outline shell and break-apart on death)
                mi.isReadable = assetPath.EndsWith("/Ch2_Gameplay_Markers.fbx", System.StringComparison.Ordinal)
                    || assetPath.EndsWith("/Ch2_Z4_Laboratory.fbx", System.StringComparison.Ordinal)
                    || assetPath.EndsWith("/Ch2_Enemies_Pickups.fbx", System.StringComparison.Ordinal);
                mi.meshCompression = ModelImporterMeshCompression.Off;
                mi.importNormals = ModelImporterNormals.Import; // keep the flat-shaded low-poly look
            }
            else
            {
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.importAnimation = false;
                mi.optimizeGameObjects = false; // the procedural walk needs the bone transforms
            }
        }

        void OnPostprocessGameObjectWithUserProperties(GameObject go, string[] names, object[] values)
        {
            if (!IsEnv || names == null || names.Length == 0) return;
            var marker = go.GetComponent<Ch2Marker>() ?? go.AddComponent<Ch2Marker>();
            for (int i = 0; i < names.Length; i++)
            {
                string v = values[i] switch
                {
                    float f => f.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    double d => d.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    bool b => b ? "true" : "false",
                    null => "",
                    _ => values[i].ToString()
                };
                marker.Set(names[i], v);
            }
        }
    }
}
