using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Peek {
    static class Bridge {
        static readonly SecurityIdentifier User = WindowsIdentity.GetCurrent().User;
        static readonly string PipeName = "UasgePeek-" + User.Value + "-" + Process.GetCurrentProcess().SessionId;

        static void Send(Signal message) {
            if (message == null) return;
            try {
                using (var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out,
                    PipeOptions.None, TokenImpersonationLevel.Identification)) {
                    pipe.Connect(450);
                    var bytes = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(message));
                    if (bytes.Length <= 16384) pipe.Write(bytes,0,bytes.Length);
                }
            } catch (IOException) {} catch (TimeoutException) {} catch (UnauthorizedAccessException) {}
        }
        public static void Listen(Action<Signal> accept) {
            var security = new PipeSecurity();
            security.SetAccessRuleProtection(true,false);
            security.AddAccessRule(new PipeAccessRule(User,PipeAccessRights.FullControl,AccessControlType.Allow));
            new Thread(new ThreadStart(delegate {
                while (true) {
                    try {
                        using (var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                            PipeTransmissionMode.Message, PipeOptions.Asynchronous, 16384, 0, security)) {
                            pipe.WaitForConnection();
                            byte[] buffer = new byte[16384];
                            var read = pipe.BeginRead(buffer,0,buffer.Length,null,null);
                            if (!read.AsyncWaitHandle.WaitOne(1200)) continue;
                            int size = pipe.EndRead(read);
                            if (size == 0 || !pipe.IsMessageComplete) continue;
                            var signal = new JavaScriptSerializer().Deserialize<Signal>(Encoding.UTF8.GetString(buffer,0,size));
                            if (signal != null) accept(signal);
                        }
                    } catch (Exception) { Thread.Sleep(35); }
                }
            })) { IsBackground = true }.Start();
        }
        static void Hook(string tool) {
            try {
                IHook adapter;
                if (!Providers.Hooks.TryGetValue(tool,out adapter)) return;
                using (var input = new StreamReader(Console.OpenStandardInput(),Encoding.UTF8)) {
                    var json = new StringBuilder();
                    char[] buf = new char[8192];
                    int n;
                    while ((n = input.Read(buf,0,buf.Length)) > 0) {
                        if (json.Length + n > 8388608) return;
                        json.Append(buf,0,n);
                    }
                    Signal s = adapter.Convert(Read.Parse(json.ToString()));
                    Send(s);
                    if (tool == "claude" && s != null && s.Limits != null)
                        Console.WriteLine(s.Model ?? "Claude Code");
                    if (tool == "gemini") Console.WriteLine("{}");
                }
            } catch (Exception) { /* Observing a hook must never block the agent. */ }
        }
        static int Run(string shell, string title, string command) {
            bool cmd = shell == "cmd";
            var info = new ProcessStartInfo {
                FileName = Path.Combine(Environment.SystemDirectory,cmd ? "cmd.exe" : @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = cmd ? "/d /s /c \"" + command + "\"" :
                    "-NoLogo -NoProfile -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(
                    command + "\nif (-not $?) { if ($LASTEXITCODE) { exit $LASTEXITCODE }; exit 1 }")),
                UseShellExecute = false
            };
            var signal = new Signal { Tool = shell, Id = Guid.NewGuid().ToString("N"),
                Project = Read.Project(Environment.CurrentDirectory), Title = title, State = "Pracuje" };
            try {
                using (var process = Process.Start(info)) {
                    Send(signal);
                    while (!process.WaitForExit(60000)) Send(signal);
                    signal.State = process.ExitCode == 0 ? "Zakończone" : "Błąd";
                    Send(signal);
                    return process.ExitCode;
                }
            } catch (System.ComponentModel.Win32Exception) {
                signal.State = "Błąd";
                Send(signal);
                return 1;
            }
        }
        public static int Main(string[] args) {
            if (args.Length == 2 && args[0] == "hook") { Hook(args[1]); return 0; }
            if (args.Length == 3 && (args[0] == "cmd" || args[0] == "powershell") &&
                args[1].Length > 0 && args[1].Length <= 100 && !string.IsNullOrWhiteSpace(args[2]))
                return Run(args[0],args[1],args[2]);
            Console.Error.WriteLine("peek cmd|powershell \"Nazwa\" \"polecenie\"  /  peek hook codex|claude|gemini|opencode");
            return 2;
        }
    }
}
