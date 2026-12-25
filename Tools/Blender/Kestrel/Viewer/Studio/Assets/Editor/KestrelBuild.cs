using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class KestrelBuild
{
    static KestrelView Setup()
    {
        if(!Application.isBatchMode || !File.Exists(".kestrel"))throw new Exception("Isolated stage only.");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var view=new GameObject("Kestrel").AddComponent<KestrelView>();
        view.sky=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Backdrop.shader");
        view.finish=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Surface.shader");
        if(!view.sky||!view.finish)throw new Exception("Missing shader");
        if(!EditorSceneManager.SaveScene(scene,"Assets/Inspection.unity")) throw new Exception("Missing scene");
        return view;
    }
    public static void Preview()
    {
        var stage=Setup();
        stage.Assemble();
        var cam=stage.Eye;
        int w=1728,h=972;
        var t=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32){antiAliasing=4};
        var image=new Texture2D(w,h,TextureFormat.RGB24,false);
        cam.targetTexture=t;
        for(int i=0;i<11;i++)
        {
            stage.Select(i);
            for(int n=0;n<3;n++)cam.Render();
            RenderTexture.active=t;
            image.ReadPixels(new Rect(0,0,w,h),0,0);
            image.Apply();
            File.WriteAllBytes("../dry/"+i+".png",image.EncodeToPNG());
            Debug.Log("REVIEW "+i);
        }
        cam.targetTexture=null;
        RenderTexture.active=null;
        UnityEngine.Object.DestroyImmediate(image);
        UnityEngine.Object.DestroyImmediate(t);
        if(ShaderUtil.ShaderHasError(stage.finish) || ShaderUtil.ShaderHasError(stage.sky))throw new Exception("Broken shader");
    }
    public static void Build()
    {
        var view=Setup();
        PlayerSettings.productName="Kestrel";
        PlayerSettings.companyName="madebywelch";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone,"com.madebywelch.kestrel.review");
        PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
        PlayerSettings.defaultIsNativeResolution=false;
        PlayerSettings.defaultScreenWidth=1600;
        PlayerSettings.defaultScreenHeight=960;
        PlayerSettings.resizableWindow=true;
        PlayerSettings.runInBackground=true;
        PlayerSettings.SplashScreen.show=false;
        PlayerSettings.SetPreloadedAssets(Array.Empty<UnityEngine.Object>());
        AssetDatabase.SaveAssets();
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/Inspection.unity"},target=BuildTarget.StandaloneOSX,locationPathName="Build/Kestrel.app",options=BuildOptions.CompressWithLz4});
        Debug.Log("KESTREL build "+report.summary.result+" errors "+report.summary.totalErrors);
        if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Build failed");
    }
}
