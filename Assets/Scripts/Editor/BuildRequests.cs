// BuildRequests.cs  (Editor only)
// Player builds asked for from outside the Editor (the unity CLI, scripts): write Library/GoF2BuildRequest.json
//   {"profile": "Assets/Settings/Build Profiles/Android™.asset", "output": "Build/HdrTest/GoF2.apk", "env": ["GOF2_ANDROID_BETA=1"]}
// ("development": true: a development build, for PlayerAssetsCheck's -gof2check or the multiplayer test flags, NetGame.TestFlag)
// and the build runs as soon as the Editor is idle (not compiling, importing, building or in Play mode); its result goes to
// Library/GoF2BuildResult.txt ("Succeeded errors 0 00:06:56 ..."). A build queued with EditorApplication.delayCall from an
// eval was lost whenever a code reload came after the eval (2026-11-28, twice in one session); the request file outlives
// reloads. The active build target must already be the profile's (BuildTargetGuard refuses the build otherwise, and the
// result says so). Publish requests by moving a completed temporary file into place.

using System.IO;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;

namespace GoF2Remake.EditorTools
{
    [InitializeOnLoad]
    public static class BuildRequests
    {
        public const string RequestPath = "Library/GoF2BuildRequest.json";
        public const string ResultPath = "Library/GoF2BuildResult.txt";

        [System.Serializable]
        class Request
        {
            public string profile;
            public string output;
            public string[] env;
            public bool development;
        }

        static BuildRequests() => EditorApplication.update += Poll;

        static void Poll()
        {
            if (!File.Exists(RequestPath) || EditorApplication.isCompiling || EditorApplication.isUpdating
                || BuildPipeline.isBuildingPlayer || EditorApplication.isPlayingOrWillChangePlaymode) return;
            ProcessRequest(RequestPath, ResultPath);
        }

        static void ProcessRequest(string path, string resultPath)
        {
            Request request;
            try
            {
                if ((System.DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalSeconds < 1) return;
                string json = File.ReadAllText(path);
                request = JsonUtility.FromJson<Request>(json);
                if (string.IsNullOrWhiteSpace(request?.profile) || json != File.ReadAllText(path)) return;
            }
            catch (System.ArgumentException) { return; }
            catch (System.IO.IOException) { return; }
            catch (System.UnauthorizedAccessException e) { Debug.LogError(e.Message); return; }

            try { File.WriteAllText(resultPath, "Running " + request.output); }
            catch (System.Exception e) { Debug.LogWarning($"BuildRequests: cannot write {resultPath}: {e.Message}"); }
            try { File.Delete(path); }
            catch (System.Exception e) { Debug.LogError($"BuildRequests: cannot claim {path}: {e.Message}"); return; }

            string result;
            var saved = new System.Collections.Generic.Dictionary<string, string>(
                Path.DirectorySeparatorChar == '\\' ? System.StringComparer.OrdinalIgnoreCase : System.StringComparer.Ordinal);
            try
            {
                foreach (var pair in request.env ?? new string[0])
                {
                    int eq = pair?.IndexOf('=') ?? -1;
                    if (eq <= 0) continue;
                    string name = pair.Substring(0, eq);
                    if (name.Contains('\0')) throw new System.ArgumentException("Invalid environment variable name.");
                    if (!saved.ContainsKey(name)) saved.Add(name, System.Environment.GetEnvironmentVariable(name));
                    System.Environment.SetEnvironmentVariable(name, eq + 1 < pair.Length ? pair.Substring(eq + 1) : null);
                }
                var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(request.profile);
                if (profile == null) throw new FileNotFoundException("No build profile at " + request.profile);
                var report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
                    { buildProfile = profile, locationPathName = request.output, options = request.development ? BuildOptions.Development : BuildOptions.None });
                result = $"{report.summary.result} errors {report.summary.totalErrors} {report.summary.totalTime} {request.output}";
            }
            catch (System.Exception e) { result = "Failed " + e; }
            finally
            {
                foreach (var pair in saved)
                    try { System.Environment.SetEnvironmentVariable(pair.Key, pair.Value); }
                    catch (System.Exception e) { result = "Failed to restore build environment: " + e.Message; }
            }
            try { File.WriteAllText(resultPath, result); }
            catch (System.Exception e) { Debug.LogError($"BuildRequests: {resultPath}: {e.Message} ({result})"); }
            Debug.Log("BuildRequests: " + result);
        }
    }
}
