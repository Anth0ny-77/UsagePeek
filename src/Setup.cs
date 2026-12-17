using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string,object>;

namespace Peek {
    // Change only our own plain command handlers, never Codex's trust decisions.
    static class Setup {
        static string[] Events(string tool) {
            switch(tool) {
                case "codex": return new[]{"SessionStart","UserPromptSubmit","Stop","Interrupt","SessionEnd"};
                case "claude": return new[]{"SessionStart","UserPromptSubmit","Stop","StopFailure","SessionEnd"};
                case "gemini": return new[]{"SessionStart","BeforeAgent","BeforeModel","AfterAgent","SessionEnd"};
                default: throw new ArgumentException("Unsupported provider");
            }
        }
        public static string FileFor(string tool) {
            if (tool=="codex") return HooksFile;
            string user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (tool=="gemini") return Path.Combine(user,".gemini","settings.json");
            if (tool!="claude") throw new ArgumentException("Unsupported provider");
            string home=Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            return Path.Combine(string.IsNullOrEmpty(home)?Path.Combine(user,".claude"):home,"settings.json");
        }
        public static bool StatusLineOwned(string file) {
            try { return Ours(Read.Parse(File.ReadAllText(file)).At("statusLine") as Json,"claude"); }
            catch(Exception) { return false; }
        }
        public static string HooksFile {
            get {
                string home = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (string.IsNullOrEmpty(home)) home = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
                return Path.Combine(home,"hooks.json");
            }
        }
        public static string Helper {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"peek.exe"); }
        }
        static string Command(string exe,string tool) {
            if (!Path.IsPathRooted(exe) || exe.IndexOfAny("$%&!^'\"|\r\n".ToCharArray())>=0 || exe.Contains("`"))
                throw new ArgumentException("Unsupported path");
            return "\"" + exe.Replace('\\','/') + "\" hook "+tool;
        }
        static bool Ours(Json handler,string tool) {
            if (handler==null || handler.Str("type")!="command" || handler.Count!=2) return false;
            string cmd = handler.Str("command");
            return cmd!=null && cmd.StartsWith("\"") && cmd.EndsWith("/peek.exe\" hook "+tool,StringComparison.OrdinalIgnoreCase);
        }
        static object[] ArrayOf(Json map,string key) {
            if (!map.ContainsKey(key)) return new object[0];
            var items = map[key] as object[];
            if (items == null) throw new InvalidDataException();
            return items;
        }
        public static bool Installed(string path,string exe,string tool="codex") {
            try {
                if (!File.Exists(path)) return false;
                var hooks = Read.Parse(File.ReadAllText(path)).At("hooks") as Json;
                return hooks!=null && Events(tool).All(evt=>ArrayOf(hooks,evt).OfType<Json>().Any(group=>
                    ArrayOf(group,"hooks").OfType<Json>().Any(c=>c.Str("command")==Command(exe,tool))));
            } catch (Exception) { return false; }
        }
        public static bool Connect(string path,string exe,bool enable,string tool="codex") {
            if (enable && !File.Exists(exe)) throw new FileNotFoundException();
            string cmd=Command(exe,tool);
            string original=File.Exists(path) ? File.ReadAllText(path) : null;
            var config=original==null ? new Json() : Read.Parse(original);
            if (config==null) throw new InvalidDataException();
            var hooks=config.At("hooks") as Json;
            if (config.ContainsKey("hooks") && hooks==null) throw new InvalidDataException();
            if (hooks==null) config["hooks"]=hooks=new Json();
            bool changed=false;
            if (enable && object.Equals(config.At("disableAllHooks"),true))
                throw new InvalidOperationException("Hooks disabled");
            // Preserve a custom Claude status line. It may belong to another tool.
            if (tool=="claude") {
                var current=config.At("statusLine") as Json;
                if (enable && (!config.ContainsKey("statusLine") || Ours(current,tool)) && current.Str("command")!=cmd) {
                    config["statusLine"]=new {type="command",command=cmd};
                    changed=true;
                } else if (!enable && Ours(current,tool)) {
                    config.Remove("statusLine");
                    changed=true;
                }
            }
            foreach(string evt in Events(tool)) {
                var groups=ArrayOf(hooks,evt).ToList();
                bool found=false;
                foreach(var value in groups.ToArray()) {
                    var group=value as Json;
                    if(group==null) throw new InvalidDataException();
                    var handlers=ArrayOf(group,"hooks").ToList();
                    foreach(var handler in handlers.OfType<Json>().Where(item=>Ours(item,tool)).ToArray()) {
                        if (enable && !found && handler.Str("command")==cmd) { found=true; continue; }
                        handlers.Remove(handler);
                        changed=true;
                        if(handlers.Count==0 && group.Count==1) groups.Remove(group);
                        else group["hooks"]=handlers.ToArray();
                    }
                }
                if(enable && !found) {
                    groups.Add(new { hooks=new[]{new { type="command", command=cmd }} });
                    changed=true;
                }
                if(groups.Count>0) hooks[evt]=groups.ToArray();
                else hooks.Remove(evt);
            }
            if (!changed) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string stamp=Guid.NewGuid().ToString("N");
            string tmp=path+".uasgepeek-"+stamp+".tmp";
            try {
                var serializer = new JavaScriptSerializer();
                File.WriteAllText(tmp,serializer.Serialize(config),new UTF8Encoding(false));
                if (original==null) File.Move(tmp,path);
                else {
                    if (File.ReadAllText(path)!=original) throw new IOException("Concurrent change");
                    File.Replace(tmp,path,path+".uasgepeek-"+stamp+".bak");
                }
            } finally { if (File.Exists(tmp)) File.Delete(tmp); }
            return true;
        }
    }
}
