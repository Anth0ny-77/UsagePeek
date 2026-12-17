using System;
using System.Collections.Generic;
using System.Linq;

namespace Peek {
    sealed class Usage {
        public string Tool, Name;
        public bool Connected;
        public Meter[] Limits = new Meter[0];
        public long Updated;
        public Usage(string tool,string name) { Tool = tool; Name = name; }
        public string Fallback { get { return Connected ? "Brak danych" : "Niepołączone"; } }
    }
    sealed class Job {
        public string Id, Tool, Title, Project, Provider, Model, Effort, State;
        public bool NoEffort, Discovered, AutoTitle;
        public long Updated;
        public bool Terminal { get { return Tool == "cmd" || Tool == "powershell"; } }
        public string Detail {
            get {
                if (Terminal) return null;
                return (Model ?? "Brak danych") + (NoEffort ? "" : "   ·   Effort  " + (Effort ?? "Brak danych"));
            }
        }
    }

    // Owned by the GUI thread. Unconfirmed activity expires without implying success.
    sealed class Store {
        public readonly Usage[] Services = Providers.All.Select(p=>new Usage(p.Id,p.UsageName)).ToArray();
        public readonly List<Job> Jobs = new List<Job>();
        public bool? ClaudeMax;
        public void SyncCodex(List<Signal> sessions,long now) {
            if (sessions==null) return;
            Jobs.RemoveAll(j=>j.Discovered && !sessions.Any(s=>s.Id==j.Id));
            foreach (var s in sessions) {
                var job=Jobs.FirstOrDefault(j=>j.Tool=="codex" && j.Id==s.Id);
                // Hook evidence takes precedence over stored turn metadata.
                if (job!=null && !job.Discovered) continue;
                Accept(s,now);
                Jobs.First(j=>j.Tool=="codex" && j.Id==s.Id).Discovered=true;
            }
        }
        public void SetUsage(string tool, bool connected, Meter[] meters, long now) {
            var row = Services.First(x => x.Tool == tool);
            row.Connected = connected;
            row.Updated = now;
            row.Limits = meters ?? new Meter[0];
        }
        public void Accept(Signal s, long now) {
            if (string.IsNullOrEmpty(s.Id) || s.Tool == null) return;
            var usage = Services.FirstOrDefault(x => x.Tool == s.Tool);
            if (usage == null && s.Tool != "cmd" && s.Tool != "powershell") return;
            if (s.State != null && !new[]{"Pracuje","Idle","Błąd","Zakończone","remove"}.Contains(s.State)) return;
            if (usage != null && s.Limits != null) {
                SetUsage(s.Tool,true,s.Limits.Where(x => x != null && !string.IsNullOrEmpty(x.Label) && !(x.Used < 0 || x.Used > 100)).Take(2).ToArray(),now);
            } else if (usage != null && usage.Tool != "codex") {
                usage.Connected = true;
            }
            Job job = Jobs.FirstOrDefault(x => x.Id == s.Id && x.Tool == s.Tool);
            if (s.State == "remove") {
                if (job != null) Jobs.Remove(job);
                if (usage != null && s.Tool != "codex" && usage.Limits.Length==0 && !Jobs.Any(j=>j.Tool==s.Tool))
                    usage.Connected = false;
                return;
            }
            if (job == null) {
                job = new Job { Id = s.Id, Tool = s.Tool, AutoTitle = s.Title==null, Title = s.Title ?? "Sesja " + s.Id.Substring(Math.Max(0,s.Id.Length-6)) };
                Jobs.Insert(0,job);
            }
            job.Discovered=false;
            if (s.ModelUpdate) {
                bool changed = job.Model != s.Model || job.Provider != s.Provider;
                job.Model = s.Model;
                job.Provider = s.Provider;
                if (changed || s.Limits != null || s.Tool != "claude") {
                    job.Effort = s.Effort;
                    job.NoEffort = s.NoEffort;
                }
            }
            job.Project = s.Project ?? job.Project;
            if (s.State != null) {
                if (job.State != s.State) { Jobs.Remove(job); Jobs.Insert(0,job); }
                job.State = s.State;
            }
            job.Updated = now;
            if (Jobs.Count > 150) Jobs.RemoveAt(Jobs.Count-1);
        }
        public void Expire(long now) {
            Jobs.RemoveAll(j => now-j.Updated > (j.Discovered ? 75 : j.Terminal ? 150 : j.State == "Pracuje" ? 1800 : 3600));
            foreach (Usage u in Services) {
                u.Limits = u.Limits.Where(m => m.Reset.HasValue ? m.Reset > now : now-u.Updated < 600).ToArray();
                if (u.Tool != "codex" && u.Limits.Length==0 && !Jobs.Any(j=>j.Tool==u.Tool)) u.Connected=false;
            }
        }
    }
}
