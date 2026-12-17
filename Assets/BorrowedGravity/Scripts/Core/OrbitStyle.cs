using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BorrowGravity
{
    // Runs after the station lighting and robot visuals have set their colours.
    [DefaultExecutionOrder(900)]
    public sealed class OrbitStyle : MonoBehaviour
    {
        readonly Dictionary<Material, Material> copies = new();

        Material ink;
        GameObject contour;

        void Start()
        {
            var shader = Resources.Load<Shader>("Shaders/OrbitToon");
            if (shader == null || !shader.isSupported) return;
            var cinematic = GetComponent<Cutscene>();
            var camera = cinematic != null ? cinematic.cam : Camera.main;
            if (camera != null) AddContours(camera);

            // Later cues activate extra scenery and actors inside the cinematic root.
            var root = GetComponentInParent<StageRoot>();
            var renderers = root != null ? root.GetComponentsInChildren<Renderer>(true)
                : FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var renderer in renderers)
            {
                if (renderer.gameObject.scene != gameObject.scene ||
                    !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    var source = materials[i];
                    if (source == null || source.shader.name != "Universal Render Pipeline/Lit" ||
                        source.renderQueue > 2500 || source.GetFloat("_Surface") > 0f ||
                        source.IsKeywordEnabled("_ALPHATEST_ON") || source.name.Contains("Glass")) continue;
                    if (!copies.TryGetValue(source, out var toon))
                    {
                        toon = new Material(source) { shader = shader, name = source.name + " (cel)" };
                        if (!source.IsKeywordEnabled("_EMISSION")) toon.SetColor("_EmissionColor", Color.black);
                        bool character = renderer is SkinnedMeshRenderer || source.name.Contains("(readable)");
                        toon.SetFloat("_Rim", character ? 0.36f : 0.12f);
                        copies.Add(source, toon);
                    }
                    materials[i] = toon;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        void AddContours(Camera camera)
        {
            var shader = Resources.Load<Shader>("Shaders/OrbitInk");
            if (shader == null || !shader.isSupported) return;
            camera.GetUniversalAdditionalCameraData().requiresDepthTexture = true;
            ink = new Material(shader);
            ink.SetFloat("_Strength", camera.orthographic ? 0.48f : 0.32f);
            contour = new GameObject("Orbit contours", typeof(MeshFilter), typeof(MeshRenderer));
            contour.transform.SetParent(camera.transform, false);
            contour.transform.localPosition = Vector3.forward;
            contour.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var renderer = contour.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = ink;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.allowOcclusionWhenDynamic = false;
        }

        void OnDestroy()
        {
            if (contour != null) Destroy(contour);
            if (ink != null) Destroy(ink);
            foreach (var material in copies.Values) Destroy(material);
        }
    }
}
