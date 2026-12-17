using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Json = System.Collections.Generic.Dictionary<string,object>;

namespace Peek {
    static class ClaudePlan {
        public static bool HasFable(Json status) {
            if (!object.Equals(status.At("loggedIn"),true)) return false;
            string type=status.Str("subscriptionType");
            return string.Equals(type,"max",StringComparison.OrdinalIgnoreCase)
                || string.Equals(type,"ultra",StringComparison.OrdinalIgnoreCase);
        }
        public static bool? Fetch() {
            var exe = new[] {
                Environment.GetEnvironmentVariable("UASGEPEEK_CLAUDE"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@".local\bin\claude.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"npm\node_modules\@anthropic-ai\claude-code\bin\claude.exe")
            }.FirstOrDefault(f=>!string.IsNullOrEmpty(f) && Path.IsPathRooted(f) && File.Exists(f));
            if (exe==null) return null;
            var info = new ProcessStartInfo(exe,"auth status") {
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,
                WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };
            using(var p=Process.Start(info))
            using(var timeout=new Timer(delegate { try { p.Kill(); } catch(Exception) {} },null,8000,Timeout.Infinite)) {
                p.StandardInput.Close();
                p.BeginErrorReadLine();
                string json=p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode!=0) return null;
                var data=Read.Parse(json);
                return object.Equals(data.At("loggedIn"),true) ? (bool?)HasFable(data) : null;
            }
        }
    }
}
