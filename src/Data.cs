using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace Peek {
    static class Read {
        public static Json Parse(string text) {
            return (Json)new JavaScriptSerializer { MaxJsonLength = 8388608, RecursionLimit = 64 }.DeserializeObject(text);
        }
        public static object At(this Json data, params string[] keys) {
            object current = data;
            foreach (string key in keys) {
                Json obj = current as Json;
                if (obj == null || !obj.TryGetValue(key, out current)) return null;
            }
            return current;
        }
        public static string Str(this Json data, params string[] keys) {
            string s = data.At(keys) as string;
            if (string.IsNullOrWhiteSpace(s) || s.Length > 512 || s.Any(char.IsControl)) return null;
            return s.Trim();
        }
        public static double? Number(this Json data, string key) {
            object n = data.At(key);
            if (!(n is int || n is long || n is decimal || n is double)) return null;
            double v = Convert.ToDouble(n, CultureInfo.InvariantCulture);
            return double.IsNaN(v) || double.IsInfinity(v) ? (double?)null : v;
        }
        public static string Project(string path) {
            if (path == null) return null;
            return path.TrimEnd('\\','/').Split('\\','/').LastOrDefault();
        }
        public static long Now { get { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); } }
    }

    sealed class Meter {
        public string Label { get; set; }
        public double? Used { get; set; }
        public bool Manual { get; set; }
        public long? Reset { get; set; }
        public static Meter From(Json data, string label, string used, string reset) {
            if (data == null) return null;
            double? percent = data.Number(used), time = data.Number(reset);
            return new Meter {
                Label = label,
                Used = percent >= 0 && percent <= 100 ? percent : null,
                Reset = time > 0 && time < 253402300800 ? (long?)time : null
            };
        }
        public string Remaining(long now) {
            if (!Reset.HasValue || Reset.Value <= now) return "Brak danych";
            long min = (Reset.Value - now + 59) / 60;
            if (min >= 1440) return min / 1440 + " d " + min % 1440 / 60 + " h";
            if (min >= 60) return min / 60 + " h " + min % 60 + " min";
            return min + " min";
        }
    }

    // Only the fields below can cross the local pipe. Raw hook input stays in the helper.
    sealed class Signal {
        public string Tool { get; set; }
        public string Id { get; set; }
        public string Project { get; set; }
        public string Title { get; set; }
        public string Model { get; set; }
        public string Provider { get; set; }
        public string Effort { get; set; }
        public bool NoEffort { get; set; }
        public bool ModelUpdate { get; set; }
        public string State { get; set; }
        public Meter[] Limits { get; set; }
    }

    interface IHook {
        Signal Convert(Json input);
    }
    class AgentHook : IHook {
        protected readonly string Tool;
        public AgentHook(string tool) { Tool = tool; }
        public virtual Signal Convert(Json data) {
            string id = data.Str("session_id"), evt = data.Str("hook_event_name");
            if (id == null) return null;
            var s = new Signal { Tool = Tool, Id = id, Project = Read.Project(data.Str("cwd")) };
            switch (evt) {
                case "SessionStart": case "Stop": case "Interrupt": case "AfterAgent": s.State = "Idle"; break;
                case "UserPromptSubmit": case "BeforeAgent": case "BeforeModel": s.State = "Pracuje"; break;
                case "StopFailure": s.State = "Błąd"; break;
                case "SessionEnd": s.State = "remove"; break;
                default: return null;
            }
            s.Model = data.Str("model");
            s.Effort = data.Str("reasoning_effort");
            s.ModelUpdate = s.Model != null || evt == "SessionStart";
            return s;
        }
    }
    sealed class Claude : AgentHook {
        public Claude() : base("claude") {}
        public override Signal Convert(Json data) {
            if (data.Str("hook_event_name") != null) return base.Convert(data);
            string id = data.Str("session_id");
            if (id == null || data.At("model") as Json == null) return null;
            var meters = new[] {
                Meter.From(data.At("rate_limits","five_hour") as Json,"5 hour","used_percentage","resets_at"),
                Meter.From(data.At("rate_limits","seven_day") as Json,"Weekly","used_percentage","resets_at")
            };
            return new Signal {
                Tool = Tool, Id = id, Project = Read.Project(data.Str("workspace","current_dir") ?? data.Str("cwd")),
                ModelUpdate = true, Model = data.Str("model","id"), Effort = data.Str("effort","level"),
                NoEffort = !data.ContainsKey("effort"), Limits = meters.Where(x => x != null).ToArray()
            };
        }
    }
    sealed class Gemini : AgentHook {
        public Gemini() : base("gemini") {}
        public override Signal Convert(Json data) {
            Signal s = base.Convert(data);
            if (s != null && data.Str("hook_event_name") == "BeforeModel") {
                s.ModelUpdate = true;
                s.Model = data.Str("llm_request","model");
                s.Effort = data.Str("llm_request","config","thinkingConfig","thinkingLevel");
            }
            return s;
        }
    }
    sealed class OpenCode : IHook {
        public Signal Convert(Json data) {
            string id = data.Str("sessionID");
            if (id == null) return null;
            return new Signal { Tool = "opencode", Id = id, Project = Read.Project(data.Str("directory")),
                Model = data.Str("modelID"), Provider = data.Str("providerID"), ModelUpdate = data.ContainsKey("modelID"),
                Effort = data.Str("reasoningEffort"), State = data.Str("state") };
        }
    }
    sealed class Provider {
        public readonly string Id, UsageName, TaskName;
        public readonly IHook Hook;
        public Provider(string id,string name,string taskName,IHook hook) {
            Id=id; UsageName=name; TaskName=taskName; Hook=hook;
        }
    }
    static class Providers {
        public static readonly Provider[] All = {
            new Provider("codex","ChatGPT / Codex","Codex",new AgentHook("codex")),
            new Provider("claude","Claude / Claude Code","Claude Code",new Claude()),
            new Provider("gemini","Gemini","Gemini",new Gemini()),
            new Provider("opencode","OpenCode","OpenCode",new OpenCode())
        };
        public static readonly Dictionary<string,IHook> Hooks = All.ToDictionary(p=>p.Id,p=>p.Hook);
        public static string DisplayName(string id) {
            if (id == "cmd") return "CMD";
            if (id == "powershell") return "PowerShell";
            return All.First(p=>p.Id==id).TaskName;
        }
    }
}
