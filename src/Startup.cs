using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Peek {
    // One shortcut for this user. Do not touch other applications or machine-wide settings.
    static class Startup {
        public static string FileName {
            get {
                var folder=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                if (string.IsNullOrEmpty(folder)) throw new DirectoryNotFoundException();
                return Path.Combine(folder,"UasgePeek.lnk");
            }
        }
        public static bool Enabled() {
            try { return Configure(FileName,Application.ExecutablePath,null); }
            catch(Exception) { return false; }
        }
        public static bool Configure(string file,string exe,bool? enable) {
            if (!File.Exists(file) && enable!=true) return false;
            if (!Path.IsPathRooted(exe) || !File.Exists(exe) ||
                !Path.GetFileName(exe).Equals("UasgePeek.exe",StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Missing executable");
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic link=null;
            try {
                link=shell.CreateShortcut(file);
                string target=link.TargetPath;
                if (File.Exists(file) && (!string.Equals(Path.GetFileName(target),"UasgePeek.exe",StringComparison.OrdinalIgnoreCase)
                    || !string.IsNullOrWhiteSpace((string)link.Arguments)))
                    throw new IOException("Unrelated shortcut");
                if (!enable.HasValue) return string.Equals(exe,target,StringComparison.OrdinalIgnoreCase);
                if (enable.Value) {
                    link.TargetPath=exe;
                    link.WorkingDirectory=Path.GetDirectoryName(exe);
                    link.Description="UasgePeek";
                    link.Save();
                } else File.Delete(file);
            } finally {
                if (link!=null) Marshal.FinalReleaseComObject(link);
                Marshal.FinalReleaseComObject(shell);
            }
            return Configure(file,exe,null);
        }
    }
}
