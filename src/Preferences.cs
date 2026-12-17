using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Peek {
    sealed class Preferences {
        public List<string> Order { get; set; }
        public Dictionary<string,string> Windows { get; set; }
        public bool ShowTasks { get; set; }
        public string Language { get; set; }
        public Dictionary<string,bool> ShowRemaining { get; set; }
        public string T(string pl,string en) { return Language=="en"?en:pl; }
        public bool Left(string key) {
            bool left;
            return ShowRemaining.TryGetValue(key,out left) && left;
        }
        // Every adapter and manual entry stores consumption. Only the view may invert it.
        public double? DisplayPercent(string key,Meter meter) {
            if (!meter.Used.HasValue || !(meter.Used>=0 && meter.Used<=100)) return null;
            return Left(key) ? 100-meter.Used.Value : meter.Used.Value;
        }
        public string PercentText(string key,double? amount) {
            if (!amount.HasValue) return T("Brak danych","No data");
            string value=amount.Value.ToString("0.#",System.Globalization.CultureInfo.GetCultureInfo(T("pl-PL","en-US")))+"%";
            return Left(key) ? T("poz. "+value,value+" left") : T("wyk. "+value,value+" used");
        }
        public bool? ShowFable { get; set; }
        public List<Entry> Entries { get; set; }
        public void RemoveEntry(string tool,string label) {
            Entries.RemoveAll(e=>e.Tool==tool && e.Label==label);
        }
        public void AddEntry(Entry entry) {
            if (!entry.Valid(Read.Now)) throw new ArgumentException("Invalid usage or deadline");
            RemoveEntry(entry.Tool,entry.Label);
            Entries.Add(entry);
            if (!Order.Contains(entry.Tool)) Order.Add(entry.Tool);
            if (entry.Label=="Fable") ShowFable=true;
            else if (Mode(entry.Tool)!=entry.Label) Windows[entry.Tool]="Oba";
        }
        public Preferences() {
            Order = new List<string>();
            Windows = new Dictionary<string,string>();
            Entries = new List<Entry>();
            ShowTasks = true;
            Language = "pl";
            ShowRemaining = new Dictionary<string,bool>();
        }
        public void Toggle(string id) {
            if (!Order.Remove(id) && Providers.Hooks.ContainsKey(id)) Order.Add(id);
        }
        public void Move(string id,int index) {
            if (Order.Remove(id)) Order.Insert(Math.Min(Order.Count,Math.Max(0,index)),id);
        }
        public string Mode(string id) {
            string value;
            return Windows.TryGetValue(id,out value) && (value=="5 hour" || value=="Weekly") ? value : "Oba";
        }
        public Meter[] Visible(Usage u) {
            string mode = Mode(u.Tool);
            long now=Read.Now;
            var meters=u.Limits.Where(m=>!m.Reset.HasValue || m.Reset>now).ToList();
            foreach(var entry in Entries.Where(e=>e.Valid(now) && e.Tool==u.Tool && e.Label!="Fable")) {
                if (meters.Any(m=>m.Label==entry.Label && m.Used.HasValue)) continue;
                meters.RemoveAll(m=>m.Label==entry.Label);
                meters.Add(entry.ToMeter());
            }
            return meters.Where(m=>mode=="Oba" || m.Label==mode)
                .OrderBy(m=>m.Label=="5 hour"?0:m.Label=="Weekly"?1:2).ToArray();
        }
        public static Preferences Load(string path) {
            try {
                var prefs = new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(path));
                prefs.Order = prefs.Order.Where(id=>id!=null && Providers.Hooks.ContainsKey(id)).Distinct().ToList();
                prefs.Entries=(prefs.Entries??new List<Entry>()).Where(e=>e!=null && e.Valid(Read.Now))
                    .GroupBy(e=>e.Tool+e.Label).Select(g=>g.Last()).ToList();
                if (prefs.Language!="en") prefs.Language="pl";
                if (prefs.ShowRemaining==null) prefs.ShowRemaining=new Dictionary<string,bool>();
                if (prefs.Windows==null) prefs.Windows=new Dictionary<string,string>();
                return prefs;
            } catch (Exception) { return new Preferences(); }
        }
        public void Save(string path) {
            Entries.RemoveAll(e=>!e.Valid(Read.Now));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(this),new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        }
    }
}
