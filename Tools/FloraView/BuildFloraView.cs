using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Heliopause
{
    public static class BuildFloraView
    {
        const string Product = "Heliopause Viewer";
        const string Bundle = "com.madebywelch.heliopause.viewer";
        const string ScenePath = "Assets/Scenes/Viewer.unity";

        static Material MaterialAsset(string name, Shader shader)
        {
            if (!shader || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException($"Viewer shader unavailable for {name}.");
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, $"Assets/Scenes/Viewer{name}.mat");
            return material;
        }

        static void CreateScene()
        {
            var flight = EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            var field = Object.FindAnyObjectByType<FloraField>(FindObjectsInactive.Include);
            if (!field || !field.leaves || !field.leaves.shader)
                throw new InvalidOperationException("The landing scene is missing its foliage material.");

            var ship = FloraViewShip.Capture(flight);
            ship.SetActive(false);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.MoveGameObjectToScene(ship, scene);
            SceneManager.SetActiveScene(scene);
            var viewer = new GameObject(Product).AddComponent<FloraView>();
            viewer.leaves = field.leaves;
            viewer.ship = ship;
            const string rain = "Assets/Heliopause/Runtime/FloraViewRain.shader";
            viewer.drops = MaterialAsset("Rain", AssetDatabase.LoadAssetAtPath<Shader>(rain));
            EditorSceneManager.CloseScene(flight, true);

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.035f, .045f, .06f);
            if (scene.rootCount != 2 || !EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Failed to create the isolated viewer scene.");

            // The studio creates its opaque surfaces with Shader.Find. Retain
            // those variants without forcing every URP keyword combination.
            var preload = new List<Object>(PlayerSettings.GetPreloadedAssets());
            foreach (var name in new[] { "Lit", "Unlit" })
                preload.Add(MaterialAsset(name, Shader.Find("Universal Render Pipeline/" + name)));
            PlayerSettings.SetPreloadedAssets(preload.ToArray());
        }

        public static void Start()
        {
            if (!Application.isBatchMode || !File.Exists(".flora-build"))
                throw new InvalidOperationException("Run Tools/FloraView/build.sh in a separate cache.");
            if ((QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline) is not UniversalRenderPipelineAsset)
                throw new InvalidOperationException("The active desktop profile requires URP.");

            PlayerSettings.productName = Product;
            PlayerSettings.companyName = "madebywelch";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, Bundle);
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.defaultScreenWidth = 1440;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SplashScreen.show = false;
            CreateScene();
            AssetDatabase.SaveAssets();

            var build = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                target = BuildTarget.StandaloneOSX,
                locationPathName = $"Build/{Product}.app",
                options = BuildOptions.CompressWithLz4
            });
            var summary = build.summary;
            Debug.Log($"VIEWER {summary.result} {summary.platform} {Bundle} scenes=1 " +
                $"bytes={summary.totalSize} warnings={summary.totalWarnings} errors={summary.totalErrors}");
            if (summary.result != BuildResult.Succeeded || summary.totalErrors != 0)
                throw new InvalidOperationException("Viewer build failed. Check the editor log.");
        }
    }
}
