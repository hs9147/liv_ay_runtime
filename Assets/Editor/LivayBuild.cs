// UaaL export 진입점 (S-E — 결정 26).
//
// 빌드를 메뉴/콘솔에서 손으로 누르면 그 설정은 재현되지 않는다. 에디터·배치·CI가
// 같은 코드를 부르도록 여기 한 자리에 둔다:
//
//   에디터   메뉴 Livay ▸ Export Android Library
//   배치     Unity -batchmode -quit -projectPath . -executeMethod LivayBuild.AndroidLibrary
//   MCP      script-execute에서 이 메서드를 직접 부른다
//
// **MCP에서 부를 때 알아 둘 것**: 빌드가 에디터 메인 스레드를 몇 분씩 잡으므로 MCP
// 플러그인이 그동안 응답하지 못하고, 호출은 "10 retries 후 실패"로 끝난다. **그래도
// 빌드는 진행되어 산출물이 나온다** — 실패로 읽고 다시 부르면 빌드를 두 번 돌리게
// 된다. 결과는 MCP 응답이 아니라 에디터 로그의 `[LivayBuild] result=`로 확인한다.
//
// `EditorApplication.delayCall`로 미루는 우회는 통하지 않는다. 에디터가 백그라운드에
// 있으면 그 큐가 처리되지 않아 아무 일도 일어나지 않는다.

using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class LivayBuild
{
    // Bootstrap이 GameBridge를 들고 있는 유일한 씬이다. 이게 빠지면 Flutter가
    // UnitySendMessage를 보낼 상대가 없다.
    const string BootstrapScene = "Assets/Livay/Scenes/Bootstrap.unity";

    // 저장소 안에 두되 커밋하지 않는다(.gitignore). 산출물은 재생성되는 것이고,
    // unityLibrary는 수백 MB다.
    public static string DefaultOutput =>
        Path.Combine(Directory.GetParent(Application.dataPath).FullName, "build", "UaaL");

    [MenuItem("Livay/Export Android Library")]
    public static void AndroidLibrary()
    {
        var output = ArgOr("-livayOutput", DefaultOutput);

        // 컴파일 중이면 Unity가 빌드를 거부하고 `BuildResult.Unknown`에
        // "Error building Player because scripts are compiling"만 남긴다 — 결과만 보면
        // 빌드가 돌다 실패한 것처럼 읽힌다. 부르기 전에 갈라 놓는다.
        if (EditorApplication.isCompiling)
            throw new Exception("[LivayBuild] 스크립트 컴파일 중이라 빌드할 수 없다. " +
                                "컴파일이 끝난 뒤 다시 부르라.");

        // Gradle 프로젝트로 내보내야 unityLibrary 모듈이 나온다. APK로 빌드하면
        // 붙일 것이 없다.
        EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
        EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;

        // 스크립트 전용 빌드를 명시적으로 끈다. 이 플래그는 BuildOptions와 별개로 에디터
        // 설정에 남고, 켜져 있으면 BuildPlayer가 관리 어셈블리만 다시 만든다. 여기서 원하는
        // 것은 언제나 온전한 export이므로 의도를 코드에 적어 둔다.
        //
        // 정직 기록: 한때 이 플래그를 "바꾼 코드가 반영되지 않는" 원인으로 지목했는데
        // **아니었다.** 원인은 export 산출물에 libil2cpp.so가 없는 것을 실패로 오해한
        // 쪽이었다(아래 참조). 그 오해로 export를 세 번 더 돌렸다.
        EditorUserBuildSettings.buildScriptsOnly = false;

        var options = new BuildPlayerOptions
        {
            scenes = new[] { BootstrapScene },
            locationPathName = output,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None,
        };

        Debug.Log($"[LivayBuild] export → {output}");
        var report = BuildPipeline.BuildPlayer(options);
        var summary = report.summary;

        // 결과를 한 줄로 남긴다. 배치 모드에서는 이 줄이 유일한 보고다.
        Debug.Log($"[LivayBuild] result={summary.result} errors={summary.totalErrors} " +
                  $"warnings={summary.totalWarnings} time={summary.totalTime} out={summary.outputPath}");

        // 리포트가 성공이어도 산출물을 확인한다 — 다만 **무엇을 확인해야 하는지 한 번
        // 틀렸다.** 처음엔 libil2cpp.so를 찾았는데, Gradle 프로젝트로 내보낼 때 그 파일은
        // 여기서 나오지 않는다: unityLibrary/build.gradle의 `buildIl2Cpp` 태스크가 앱을
        // 빌드할 때 만든다. 그래서 없는 것이 정상이고, 그걸 실패로 읽어 export를 세 번
        // 더 돌렸다.
        //
        // 이 단계가 낼 수 있는 것은 **il2cpp가 C#을 C++로 옮겼는가**까지다.
        if (summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded &&
            PlayerSettings.GetScriptingBackend(
                UnityEditor.Build.NamedBuildTarget.Android) == ScriptingImplementation.IL2CPP)
        {
            var converted = Path.Combine(output, "unityLibrary", "src", "main",
                                         "Il2CppOutputProject", "Source", "il2cppOutput");
            if (!Directory.Exists(converted))
            {
                Debug.LogError("[LivayBuild] 성공으로 끝났는데 il2cpp 변환 결과가 없다 — " +
                               "바꾼 C#이 앱에 들어가지 않는다.");
                if (Application.isBatchMode) EditorApplication.Exit(2);
                else throw new Exception("[LivayBuild] export produced no il2cpp output");
            }
        }

        if (summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            // 배치 모드에서 실패를 종료 코드로 알린다 — 로그를 읽지 않는 호출자도 있다.
            if (Application.isBatchMode)
                EditorApplication.Exit(1);
            else
                throw new Exception($"[LivayBuild] export failed: {summary.result}");
        }
    }

    // ──────────────────────────────────────────────────────────────────
    // WebGL — Studio 저작 테스트용 (결정 26·27, U7 해소)
    // ──────────────────────────────────────────────────────────────────
    //
    // universe의 UaaL과 **다른 목적이다.** 저쪽은 출하 성능이 기준이고, 이쪽은 작가가
    // 자기 정의를 눌러 보는 자리다 — 프리뷰라 출하 충실도가 필요 없다(결정 26).
    //
    // React `PlayPanel`(TS 참조 엔진)과 병행한다. 규칙이 맞는지는 저쪽이 빠르고,
    // 실제로 어떻게 보이는지는 이쪽만 답할 수 있다.

    [MenuItem("Livay/Export WebGL (Studio)")]
    public static void WebGLPlayer()
    {
        var output = ArgOr("-livayOutput", DefaultWebGLOutput);

        if (EditorApplication.isCompiling)
            throw new Exception("[LivayBuild] 스크립트 컴파일 중이라 빌드할 수 없다. " +
                                "컴파일이 끝난 뒤 다시 부르라.");

        // 압축을 끄는 이유: Vite 개발 서버가 .gz/.br에 Content-Encoding을 붙여 주지
        // 않으면 브라우저가 못 읽는다. 저작 테스트라 전송량보다 "그냥 켜지는 것"이 낫다.
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
        // 프리뷰는 화면 크기가 자주 바뀐다(패널 안에 들어간다).
        PlayerSettings.runInBackground = true;

        var options = new BuildPlayerOptions
        {
            scenes = new[] { BootstrapScene },
            locationPathName = output,
            target = BuildTarget.WebGL,
            targetGroup = BuildTargetGroup.WebGL,
            options = BuildOptions.None,
        };

        Debug.Log($"[LivayBuild] webgl → {output}");
        var report = BuildPipeline.BuildPlayer(options);
        var summary = report.summary;
        Debug.Log($"[LivayBuild] result={summary.result} errors={summary.totalErrors} " +
                  $"warnings={summary.totalWarnings} time={summary.totalTime} out={summary.outputPath}");

        if (summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            if (Application.isBatchMode)
                EditorApplication.Exit(1);
            else
                throw new Exception($"[LivayBuild] webgl export failed: {summary.result}");
        }
    }

    public static string DefaultWebGLOutput =>
        Path.Combine(Directory.GetParent(Application.dataPath).FullName, "build", "WebGL");

    /// 커맨드라인 인자를 읽는다. 없으면 기본값.
    static string ArgOr(string name, string fallback)
    {
        var args = Environment.GetCommandLineArgs();
        for (var i = 0; i < args.Length - 1; i++)
            if (args[i] == name)
                return args[i + 1];
        return fallback;
    }
}
