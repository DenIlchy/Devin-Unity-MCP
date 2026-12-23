using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Compilation;

namespace Devin.UnityMcp
{
    // Compiler messages from the last compilation, kept in SessionState so they
    // survive the domain reload that follows a script compile.
    public static class CompileMessageStore
    {
        const string Key = "DevinMcp.LastCompile";
        const string StartedSeqKey = "DevinMcp.CompileStartedSeq";
        const string FinishedSeqKey = "DevinMcp.CompileFinishedSeq";
        static bool _initialized;

        public static int StartedSeq
        {
            get => SessionState.GetInt(StartedSeqKey, 0);
            set => SessionState.SetInt(StartedSeqKey, value);
        }

        public static int FinishedSeq
        {
            get => SessionState.GetInt(FinishedSeqKey, 0);
            set => SessionState.SetInt(FinishedSeqKey, value);
        }

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            CompilationPipeline.compilationStarted += _ =>
            {
                StartedSeq++;
                Clear();
            };
            CompilationPipeline.assemblyCompilationFinished += (_, messages) => Append(messages);
            CompilationPipeline.compilationFinished += _ => FinishedSeq++;
        }

        public static void Clear() => SessionState.SetString(Key, "");

        public static void Append(CompilerMessage[] messages)
        {
            var arr = Read();
            foreach (var m in messages)
            {
                if (m.type == CompilerMessageType.Error || m.type == CompilerMessageType.Warning)
                {
                    arr.Add(new JObject
                    {
                        ["file"] = m.file ?? "",
                        ["line"] = m.line,
                        ["column"] = m.column,
                        ["type"] = m.type == CompilerMessageType.Error ? "error" : "warning",
                        ["message"] = m.message
                    });
                }
            }
            Write(arr);
        }

        public static JArray Read()
        {
            var s = SessionState.GetString(Key, "");
            if (string.IsNullOrEmpty(s)) return new JArray();
            try { return JArray.Parse(s); } catch { return new JArray(); }
        }

        static void Write(JArray arr) => SessionState.SetString(Key, arr.ToString(Newtonsoft.Json.Formatting.None));

        public static JObject Summary()
        {
            var arr = Read();
            var errors = 0;
            var warnings = 0;
            foreach (var m in arr)
            {
                if (m["type"]?.Value<string>() == "error") errors++;
                else warnings++;
            }
            return new JObject { ["errors"] = errors, ["warnings"] = warnings, ["messages"] = arr };
        }
    }
}
