using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// File-based command channel that lets an external automation agent drive this editor while it is open
    /// (the project lock prevents batch-mode runs while the editor is up).
    ///
    /// Request:  Temp/AgentBridge/in/{id}.json   {"id":"..","cmd":"..","args":[".."]}
    /// Response: Temp/AgentBridge/out/{id}.json  {"id":"..","ok":true,"result":"..","error":".."}
    /// State:    Temp/AgentBridge/state.json (heartbeat), compile.json (last compile), console.log (log capture)
    ///
    /// Only static methods on types in the SubGame.* namespaces can be executed. Temp/ is wiped when the editor
    /// closes, so nothing here persists or ships; the whole folder can be deleted without affecting the game.
    /// </summary>
    [InitializeOnLoad]
    public static class AgentBridge
    {
        [Serializable]
        private class Request
        {
            public string id;
            public string cmd;
            public string[] args;
        }

        [Serializable]
        private class Response
        {
            public string id;
            public bool ok;
            public string result;
            public string error;
        }

        [Serializable]
        private class State
        {
            public int pid;
            public string domainLoadedAt;
            public string time;
            public bool isCompiling;
            public bool isUpdating;
            public bool isPlaying;
            public bool isPaused;
            public bool compileFailed;
            public string activeScene;
            public bool sceneDirty;
            public string unityVersion;
        }

        [Serializable]
        private class CompileMessage
        {
            public string assembly;
            public string type;
            public string file;
            public int line;
            public string message;
        }

        [Serializable]
        private class CompileReport
        {
            public string startedAt;
            public string finishedAt;
            public int errors;
            public int warnings;
            public List<CompileMessage> messages = new List<CompileMessage>();
        }

        private static readonly string Root = Path.GetFullPath("Temp/AgentBridge");
        private static readonly string InDir = Path.Combine(Root, "in");
        private static readonly string OutDir = Path.Combine(Root, "out");
        private static readonly string StatePath = Path.Combine(Root, "state.json");
        private static readonly string CompilePath = Path.Combine(Root, "compile.json");
        private static readonly string ConsolePath = Path.Combine(Root, "console.log");
        private static readonly object ConsoleLock = new object();

        private static readonly string DomainLoadedAt = DateTime.Now.ToString("o");
        private static double nextPollTime;
        private static double nextStateTime;
        private static CompileReport compileReport;

        static AgentBridge()
        {
            Directory.CreateDirectory(InDir);
            Directory.CreateDirectory(OutDir);

            EditorApplication.update -= Update;
            EditorApplication.update += Update;
            CompilationPipeline.compilationStarted -= OnCompilationStarted;
            CompilationPipeline.compilationStarted += OnCompilationStarted;
            CompilationPipeline.assemblyCompilationFinished -= OnAssemblyCompiled;
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompiled;
            CompilationPipeline.compilationFinished -= OnCompilationFinished;
            CompilationPipeline.compilationFinished += OnCompilationFinished;
            Application.logMessageReceivedThreaded -= OnLog;
            Application.logMessageReceivedThreaded += OnLog;

            WriteState();
        }

        private static void Update()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now >= nextStateTime)
            {
                nextStateTime = now + 1.0;
                WriteState();
            }

            if (now < nextPollTime) return;
            nextPollTime = now + 0.2;

            string[] files;
            try
            {
                files = Directory.GetFiles(InDir, "*.json");
            }
            catch (Exception)
            {
                Directory.CreateDirectory(InDir);
                return;
            }

            if (files.Length == 0) return;
            Array.Sort(files, StringComparer.Ordinal);

            // One command per tick keeps long operations (refresh, scene builds) from stacking up inside a single update.
            string file = files[0];
            Request request;
            try
            {
                request = JsonUtility.FromJson<Request>(File.ReadAllText(file));
                File.Delete(file);
            }
            catch (IOException)
            {
                return; // still being written; retry next tick
            }
            catch (Exception e)
            {
                SafeDelete(file);
                WriteResponse(new Response { id = Path.GetFileNameWithoutExtension(file), ok = false, error = "Bad request: " + e.Message });
                return;
            }

            if (request == null || string.IsNullOrEmpty(request.cmd))
            {
                WriteResponse(new Response { id = Path.GetFileNameWithoutExtension(file), ok = false, error = "Empty command" });
                return;
            }

            if (string.IsNullOrEmpty(request.id)) request.id = Path.GetFileNameWithoutExtension(file);
            if (request.args == null) request.args = Array.Empty<string>();

            var response = new Response { id = request.id };
            try
            {
                response.result = Execute(request);
                response.ok = true;
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                response.ok = false;
                response.error = e.InnerException.GetType().Name + ": " + e.InnerException.Message + "\n" + e.InnerException.StackTrace;
            }
            catch (Exception e)
            {
                response.ok = false;
                response.error = e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace;
            }

            WriteResponse(response);
        }

        private static string Execute(Request request)
        {
            switch (request.cmd)
            {
                case "ping":
                    WriteState();
                    return File.ReadAllText(StatePath);

                case "refresh":
                    AssetDatabase.Refresh(ImportAssetOptions.Default);
                    return "refreshed; compiling=" + EditorApplication.isCompiling;

                case "compile":
                    CompilationPipeline.RequestScriptCompilation();
                    return "compilation requested";

                case "import":
                    foreach (string path in request.args)
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    return "imported " + request.args.Length;

                case "exec":
                    return Exec(request.args);

                case "menu":
                    return EditorApplication.ExecuteMenuItem(request.args[0]) ? "ok" : "menu item not found: " + request.args[0];

                case "play":
                    if (!EditorApplication.isPlaying) EditorApplication.EnterPlaymode();
                    return "entering play mode";

                case "stop":
                    if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
                    return "exiting play mode";

                case "pause":
                    EditorApplication.isPaused = request.args.Length == 0 || request.args[0] != "false";
                    return "paused=" + EditorApplication.isPaused;

                case "openscene":
                    return OpenScene(request.args);

                case "savescenes":
                    return EditorSceneManager.SaveOpenScenes() ? "saved" : "save failed";

                case "tests":
                    return AgentBridgeTests.Run(request.args.Length > 0 ? request.args[0] : "EditMode",
                        request.args.Length > 1 ? request.args[1] : null);

                case "clearconsole":
                    lock (ConsoleLock) File.WriteAllText(ConsolePath, string.Empty);
                    return "cleared";

                default:
                    throw new ArgumentException("Unknown command: " + request.cmd);
            }
        }

        private static string OpenScene(string[] args)
        {
            string path = args[0];
            bool force = args.Length > 1 && args[1] == "discard";
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            {
                var scene = EditorSceneManager.GetSceneAt(i);
                if (scene.isDirty && !force)
                    throw new InvalidOperationException("Open scene '" + scene.path + "' has unsaved changes; refusing to switch.");
            }

            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            return "opened " + path;
        }

        private static string Exec(string[] args)
        {
            if (args.Length == 0) throw new ArgumentException("exec needs Type.Method");

            string target = args[0];
            int split = target.LastIndexOf('.');
            if (split <= 0) throw new ArgumentException("exec target must be Namespace.Type.Method");

            string typeName = target.Substring(0, split);
            string methodName = target.Substring(split + 1);
            if (!typeName.StartsWith("SubGame.", StringComparison.Ordinal))
                throw new UnauthorizedAccessException("Only SubGame.* types can be executed.");

            Type type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType(typeName, false))
                .FirstOrDefault(t => t != null);
            if (type == null) throw new TypeLoadException("Type not found: " + typeName);

            string[] callArgs = args.Skip(1).ToArray();
            MethodInfo method = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .FirstOrDefault(m => m.Name == methodName && m.GetParameters().Length == callArgs.Length);
            if (method == null) throw new MissingMethodException(typeName, methodName + "/" + callArgs.Length);

            ParameterInfo[] parameters = method.GetParameters();
            var values = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
                values[i] = Convert.ChangeType(callArgs[i], parameters[i].ParameterType, System.Globalization.CultureInfo.InvariantCulture);

            object value = method.Invoke(null, values);
            if (value == null) return "null";
            if (value is string s) return s;
            if (value.GetType().IsPrimitive) return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
            return JsonUtility.ToJson(value);
        }

        private static void OnCompilationStarted(object context)
        {
            compileReport = new CompileReport { startedAt = DateTime.Now.ToString("o") };
            WriteJson(CompilePath, compileReport);
        }

        private static void OnAssemblyCompiled(string assemblyPath, CompilerMessage[] messages)
        {
            if (compileReport == null) compileReport = new CompileReport { startedAt = DateTime.Now.ToString("o") };
            foreach (CompilerMessage m in messages)
            {
                if (m.type == CompilerMessageType.Error) compileReport.errors++;
                else if (m.type == CompilerMessageType.Warning) compileReport.warnings++;
                else continue;

                compileReport.messages.Add(new CompileMessage
                {
                    assembly = Path.GetFileName(assemblyPath),
                    type = m.type.ToString(),
                    file = m.file,
                    line = m.line,
                    message = m.message
                });
            }

            WriteJson(CompilePath, compileReport);
        }

        private static void OnCompilationFinished(object context)
        {
            if (compileReport == null) return;
            compileReport.finishedAt = DateTime.Now.ToString("o");
            WriteJson(CompilePath, compileReport);
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            var sb = new StringBuilder();
            sb.Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append(" [").Append(type).Append("] ").Append(condition);
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                string[] lines = (stackTrace ?? string.Empty).Split('\n');
                for (int i = 0; i < Math.Min(lines.Length, 6); i++)
                {
                    if (lines[i].Length > 0) sb.Append("\n    ").Append(lines[i]);
                }
            }

            sb.Append('\n');
            lock (ConsoleLock)
            {
                try
                {
                    File.AppendAllText(ConsolePath, sb.ToString());
                }
                catch (Exception)
                {
                    // Logging must never throw back into Unity's log pipeline.
                }
            }
        }

        private static void WriteState()
        {
            var active = EditorSceneManager.GetActiveScene();
            var state = new State
            {
                pid = System.Diagnostics.Process.GetCurrentProcess().Id,
                domainLoadedAt = DomainLoadedAt,
                time = DateTime.Now.ToString("o"),
                isCompiling = EditorApplication.isCompiling,
                isUpdating = EditorApplication.isUpdating,
                isPlaying = EditorApplication.isPlaying,
                isPaused = EditorApplication.isPaused,
                compileFailed = EditorUtility.scriptCompilationFailed,
                activeScene = active.path,
                sceneDirty = active.isDirty,
                unityVersion = Application.unityVersion
            };
            WriteJson(StatePath, state);
        }

        private static void WriteResponse(Response response)
        {
            WriteJson(Path.Combine(OutDir, response.id + ".json"), response);
        }

        private static void WriteJson(string path, object value)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(value, true));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception)
            {
                // The agent polls; a missed write is retried on the next tick.
            }
        }

        private static void SafeDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
                // ignored
            }
        }
    }
}
