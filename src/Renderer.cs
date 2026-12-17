using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Reflection;

namespace Peek {
    sealed class Renderer : IDisposable {
        const int W = Layout.Width, Header = 49;
        static readonly Color White = Color.White, Gray = Color.FromArgb(192,192,198);
        static readonly Color Line = Color.FromArgb(43,43,46);
        readonly Dictionary<string,Bitmap> logos = new Dictionary<string,Bitmap>();
        readonly Font normal = new Font("Segoe UI Semibold",15,GraphicsUnit.Pixel);
        readonly Font small = new Font("Segoe UI Semibold",15,GraphicsUnit.Pixel);
        readonly Font bold = new Font("Segoe UI Semibold",16,GraphicsUnit.Pixel);
        readonly Store store;
        Bitmap layer;
        public bool Tasks;
        public int Scroll;
        public Preferences Prefs;
        public bool Settings, HookReady;
        public bool Connections,ClaudeReady,GeminiReady,AutoStart;
        public string Choice,Note;
        public bool Display;
        readonly string[] displayKeys=Providers.All.Select(p=>p.Id).Concat(new[]{"fable"}).ToArray();
        public bool ShowFable {
            get {
                return Prefs.ShowFable ?? (store.ClaudeMax==true || FableEntry!=null ||
                    store.Jobs.Any(j=>j.Tool=="claude" && j.Model!=null &&
                        j.Model.StartsWith("claude-fable-",StringComparison.OrdinalIgnoreCase)));
            }
        }
        string T(string pl,string en) { return Prefs.T(pl,en); }
        string Missing { get { return T("Brak danych","No data"); } }
        public string Held;
        public int Drop = -1;
        public float DragY;
        public Renderer(Store state,Preferences prefs=null) {
            Prefs = prefs ?? new Preferences();
            store = state;
            var assembly = Assembly.GetExecutingAssembly();
            foreach (string file in assembly.GetManifestResourceNames().Where(x => x.EndsWith(".png"))) {
                using (var stream = assembly.GetManifestResourceStream(file))
                using (var img = Image.FromStream(stream))
                    logos.Add(file.Split('.')[0],new Bitmap(img));
            }
        }
        public void Dispose() {
            if (layer!=null) layer.Dispose();
            foreach (var b in logos.Values) b.Dispose();
            normal.Dispose(); small.Dispose(); bold.Dispose();
        }
        public bool Tab(float x,float y) {
            if (y < 0 || y >= Header) return false;
            if (Settings && !Connections && !Display && x>=202 && x<298) {
                Prefs.Language=x<250?"pl":"en";
                Note=null;
                return true;
            }
            if (x >= W-49) {
                if (Display) Display=false;
                else if (Connections) Connections=false;
                else Settings=!Settings;
                Note=null;
            } else {
                if (Settings || x<9 || x>165 || (x>=78 && !Prefs.ShowTasks)) return false;
                Tasks = x >= 78;
            }
            Scroll = 0;
            return true;
        }
        string[] Backends {
            get {
                return store.Jobs.Where(j => j.Tool == "opencode" && j.Provider != null)
                    .Select(j => j.Provider).Distinct().OrderBy(name => name).ToArray();
            }
        }
        public Usage[] Rows {
            get { return Prefs.Order.Select(id=>store.Services.First(u=>u.Tool==id)).ToArray(); }
        }
        bool Fable(Usage u) { return u.Tool=="claude" && ShowFable; }
        Entry FableEntry {
            get { return Prefs.Entries.FirstOrDefault(e=>e.Tool=="claude" && e.Label=="Fable" && e.Valid(Read.Now)); }
        }
        int RowHeight(Usage row) {
            return 54 + Prefs.Visible(row).Length*36 + (row.Tool=="opencode" ? Backends.Length*24 : 0)
                + (Fable(row)?36:0);
        }
        public string HitRow(float y) {
            if (Settings || Tasks || y<Header) return null;
            float top=Header-Scroll;
            foreach (var u in Rows) {
                top+=RowHeight(u);
                if (y<top) return u.Tool;
            }
            return null;
        }
        public int Destination(float y) {
            int index=0,top=Header-Scroll;
            foreach (var u in Rows) {
                int h=RowHeight(u);
                if (y<top+h/2f) break;
                if (u.Tool!=Held) index++;
                top+=h;
            }
            return index;
        }
        const int TaskY=Header+4*47+2*34;
        public bool Option(float x,float y,Action connect) {
            if (!Settings || y<Header) return false;
            y+=Scroll;
            Note=null;
            if (Display) {
                int i=(int)((y-Header)/74);
                if (i<0 || i>=displayKeys.Length || (y-Header)%74<31) return false;
                Prefs.ShowRemaining[displayKeys[i]]=x>=190;
                return true;
            }
            if (Connections) {
                int row=(int)((y-Header)/62);
                if (row<0 || row>=5) return false;
                if (row==3) {
                    Prefs.ShowFable=!ShowFable;
                    if (ShowFable && !Prefs.Order.Contains("claude")) Prefs.Toggle("claude");
                } else {
                    Choice=new[]{"codex","claude","gemini","fable","manual"}[row];
                    connect();
                }
                return true;
            }
            int top=Header;
            foreach (var provider in Providers.All) {
                if (y<top+47) {
                    Prefs.Toggle(provider.Id);
                    return true;
                }
                top+=47;
                if (provider.Id!="codex" && provider.Id!="claude") continue;
                if (y<top+34) {
                    if (Prefs.Order.Contains(provider.Id))
                        Prefs.Windows[provider.Id]=x<142 ? "5 hour" : x<244 ? "Weekly" : "Oba";
                    return true;
                }
                top+=34;
            }
            if (y<TaskY+47) {
                Prefs.ShowTasks=!Prefs.ShowTasks;
                if (!Prefs.ShowTasks) Tasks=false;
                return true;
            }
            if (y<TaskY+94) { Choice="startup"; connect(); return true; }
            if (y<TaskY+141) { Connections=true; Scroll=0; return true; }
            if (y<TaskY+188) { Display=true; Scroll=0; return true; }
            return false;
        }
        IEnumerable<string> DetailLines(Job job) {
            if (job.Terminal) yield break;
            string detail = (job.Model ?? Missing) + (job.NoEffort ? "" : T("   ·   Wysiłek  ","   ·   Effort  ") + (job.Effort ?? Missing));
            if (detail.Length <= 29) { yield return detail; yield break; }
            string model = job.Model ?? Missing;
            while (model.Length > 0) {
                int n = Math.Min(25,model.Length);
                if (char.IsHighSurrogate(model[n-1]) && n>1) n--;
                yield return model.Substring(0,n);
                model = model.Substring(n);
            }
            if (!job.NoEffort) yield return T("Wysiłek  ","Effort  ") + (job.Effort ?? Missing);
        }
        int JobHeight(Job job) { return 60 + DetailLines(job).Count()*21; }
        int OptionsHeight { get { return Display ? displayKeys.Length*74 : Connections ? 366 : TaskY+188-Header; } }
        int Content { get { return Settings ? OptionsHeight : Tasks ? store.Jobs.Where(j=>j.State!=null).Sum(j=>JobHeight(j)) :
            Rows.Sum(u => RowHeight(u)); } }
        // Both tabs share a frame so the tab strip stays under the pointer.
        public int Preferred { get { return Settings ? Header+OptionsHeight+8 :
            Math.Min(464,Math.Max(Tasks ? 288 : 165,Header+8+Rows.Sum(u=>RowHeight(u)))); } }
        static float Mix(float a,float b,float t) { return a+(b-a)*t; }

        // All four curves share endpoints between the droplet and the rounded panel.
        public static GraphicsPath Outline(Layout l,float progress) {
            float t = progress*progress*(3-2*progress);
            float top = Mix(l.Anchor-16,0,t), bottom = Mix(l.Anchor+16,l.Height,t);
            float w = Mix(19,W,t), r = Mix(8,21,t);
            float a = 21*t, bend = 8*(1-t);
            var p = new GraphicsPath();
            p.StartFigure();
            p.AddBezier(0,top+a, 0,top+Mix(9,9.4f,t), Mix(6,9.4f,t),top+bend, Mix(11,21,t),top+bend);
            p.AddLine(Mix(11,21,t),top+bend,w-r,top+bend);
            p.AddBezier(w-r,top+bend,w-r*.448f,top+bend,w,top+bend+r*.448f,w,top+bend+r);
            p.AddLine(w,top+bend+r,w,bottom-bend-r);
            p.AddBezier(w,bottom-bend-r,w,bottom-bend-r*.448f,w-r*.448f,bottom-bend,w-r,bottom-bend);
            p.AddLine(w-r,bottom-bend,Mix(11,21,t),bottom-bend);
            p.AddBezier(Mix(11,21,t),bottom-bend,Mix(6,9.4f,t),bottom-bend,0,bottom-Mix(9,9.4f,t),0,bottom-a);
            p.CloseFigure();
            if (!l.Left) using (var matrix = new Matrix(-1,0,0,1,W,0)) p.Transform(matrix);
            return p;
        }
        public Bitmap Draw(Layout layout,float progress) {
            var size = layout.Size;
            var b = new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
            Frame(layout,progress,b);
            return b;
        }
        public void Frame(Layout layout,float progress,Bitmap b) {
            using (var g = Graphics.FromImage(b))
            using (var shape = Outline(layout,progress)) {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.ScaleTransform(layout.Scale,layout.Scale);
                float fade = Math.Max(0,1-progress*3f);
                using (var brush = new SolidBrush(Color.FromArgb((int)(49*fade),(int)(50*fade),(int)(55*fade)))) g.FillPath(brush,shape);
                if (fade>0) {
                    using (var dot=new SolidBrush(Color.FromArgb((int)(255*fade),Color.White)))
                        g.FillEllipse(dot,(layout.Left ? 10.5f : W-10.5f)-3.4f,layout.Anchor-3.4f,6.8f,6.8f);
                }
                if (layer!=null && (progress==0 || progress==1 || layer.Size!=b.Size)) {
                    layer.Dispose();
                    layer=null;
                }
                if (progress==1) {
                    g.SetClip(shape);
                    Paint(g,layout.Height);
                } else if (progress>.54f) {
                    if (layer==null) {
                        layer=new Bitmap(b.Width,b.Height,PixelFormat.Format32bppPArgb);
                        using(var ink=Graphics.FromImage(layer)) {
                            ink.ScaleTransform(layout.Scale,layout.Scale);
                            ink.SmoothingMode=SmoothingMode.AntiAlias;
                            ink.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                            ink.InterpolationMode=InterpolationMode.HighQualityBicubic;
                            Paint(ink,layout.Height);
                        }
                    }
                    var state=g.Save();
                    g.SetClip(shape);
                    g.ResetTransform();
                    g.DrawImageUnscaled(layer,(int)((layout.Left?-10:10)*(1-progress)*layout.Scale),0);
                    g.Restore(state);
                    using(var shade=new SolidBrush(Color.FromArgb((int)(255*(1-progress)/.46f),0,0,0)))
                        g.FillPath(shade,shape);
                }
            }
        }
        void Text(Graphics g,string value,Font font,Color color,float x,float y,float width,bool right=false) {
            using (var brush = new SolidBrush(color))
            using (var fmt = new StringFormat(StringFormat.GenericTypographic)) {
                fmt.Alignment = right ? StringAlignment.Far : StringAlignment.Near;
                fmt.LineAlignment = StringAlignment.Center;
                fmt.FormatFlags = StringFormatFlags.NoWrap;
                fmt.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(value ?? Missing,font,brush,new RectangleF(x,y-11,width,22),fmt);
            }
        }
        static void Rect(Graphics g, Color color, float x,float y,float w,float h) {
            using (var b = new SolidBrush(color)) g.FillRectangle(b,x,y,w,h);
        }
        void Rule(Graphics g,int y) { Rect(g,Line,19,y,W-38,1); }
        void Logo(Graphics g,string key,int y) {
            if (logos.ContainsKey(key)) g.DrawImage(logos[key],18,y-12,24,24);
            else {
                using (var pen = new Pen(key == "cmd" ? Color.Silver : Color.DeepSkyBlue,2)) {
                    g.DrawLines(pen,new[]{new Point(22,y-6),new Point(29,y),new Point(22,y+6)});
                    g.DrawLine(pen,29,y+6,37,y+6);
                }
            }
        }
        void Gear(Graphics g) {
            var state=g.Save();
            g.TranslateTransform(W-28,25);
            using (var p=new Pen(Gray,1.65f)) {
                if (Settings) g.DrawLines(p,new[]{new Point(-7,0),new Point(-2,5),new Point(7,-5)});
                else {
                    g.DrawEllipse(p,-3,-3,6,6);
                    var points=new PointF[32];
                    for(int i=0;i<points.Length;i++) {
                        double a=(i-.5)*Math.PI/16;
                        float r=i%4<2 ? 9 : 7;
                        points[i]=new PointF((float)Math.Cos(a)*r,(float)Math.Sin(a)*r);
                    }
                    g.DrawPolygon(p,points);
                }
            }
            g.Restore(state);
        }
        void Toggle(Graphics g,bool on,int cy) {
            using (var brush=new SolidBrush(on ? White : Color.FromArgb(65,65,69))) {
                g.FillEllipse(brush,W-54,cy-9,18,18);
                g.FillEllipse(brush,W-38,cy-9,18,18);
                g.FillRectangle(brush,W-45,cy-9,16,18);
            }
            g.FillEllipse(on ? Brushes.Black : Brushes.White,W-(on ? 35 : 51),cy-6,12,12);
        }
        string WindowText(string label) {
            switch(label) {
                case "5 hour": return T("5 godz.","5 hour");
                case "Weekly": return T("Tydzień","Weekly");
                case "Oba": return T("Oba","Both");
                case "Brak danych": return Missing;
                default: return label;
            }
        }
        int TWidth(int pl,int en) { return Prefs.Language=="en"?en:pl; }
        void Options(Graphics g,int y) {
            if (Display) {
                foreach(string id in displayKeys) {
                    bool left=Prefs.Left(id);
                    Logo(g,id=="fable"?"claude":id,y+21);
                    Text(g,id=="fable"?"Claude  ·  Fable":Providers.All.First(p=>p.Id==id).UsageName,bold,White,52,y+21,280);
                    Text(g,T("Wykorzystano","Used"),small,left?Gray:White,52,y+49,131);
                    Text(g,T("Pozostało","Remaining"),small,left?White:Gray,199,y+49,132);
                    Rect(g,White,left?199:52,y+63,left?TWidth(67,74):TWidth(96,34),1.5f);
                    y+=74;
                    Rule(g,y);
                }
                return;
            }
            if (Connections) {
                string[] titles={"Codex","Claude Code","Gemini CLI",T("Fable w Claude","Fable in Claude"),T("Limity z aplikacji","App limits")};
                string[] hints={HookReady?T("Zatwierdź w Codex → Settings → Hooks","Approve in Codex → Settings → Hooks"):T("Zadania z terminala i aplikacji","Desktop and terminal sessions"),
                    ClaudeReady ? T("Hooki włączone · uruchom nową sesję","Hooks enabled · start a new session") : T("Sesje Code i linia statusu CLI","Code sessions and CLI status line"),
                    GeminiReady ? T("Hooki włączone","Hooks enabled") : T("Model i stan sesji","Model and session status"),
                    T("Osobny limit tygodniowy","Separate weekly limit"),
                    T("Wpis ręczny · Claude, Fable lub Codex","Manual entry · Claude, Fable or Codex")};
                bool[] enabled={HookReady,ClaudeReady,GeminiReady};
                for(int i=0;i<titles.Length;i++) {
                    if (i<3) Logo(g,Providers.All[i].Id,y+20);
                    Text(g,titles[i],bold,White,i<3?52:20,y+19,200);
                    Text(g,hints[i],small,Gray,20,y+42,W-39);
                    if (i<3) Text(g,enabled[i]?T("Odłącz","Disconnect"):T("Podłącz","Connect"),normal,White,W-110,y+19,90,true);
                    else if (i==3) Toggle(g,ShowFable,y+21);
                    else Text(g,T("Dodaj  ›","Add  ›"),normal,White,W-125,y+19,105,true);
                    y+=62;
                    Rule(g,y);
                }
                Text(g,Note??T("Kliknij ✓, aby wrócić","Click ✓ to go back"),small,Gray,20,y+23,W-40);
                return;
            }
            foreach(var provider in Providers.All) {
                bool on=Prefs.Order.Contains(provider.Id);
                Logo(g,provider.Id,y+24);
                Text(g,provider.UsageName,bold,on?White:Gray,52,y+23,232);
                Toggle(g,on,y+24);
                y+=47;
                if (provider.Id=="codex" || provider.Id=="claude") {
                    if (on) {
                        int index=0;
                        foreach(var mode in new[]{"5 hour","Weekly","Oba"}) {
                            bool selected=Prefs.Mode(provider.Id)==mode;
                            int x=52+index++*101;
                            Text(g,WindowText(mode),small,selected?White:Gray,x,y+9,76);
                            if (selected) Rect(g,White,x,y+23,mode=="Weekly"?46:mode=="Oba"?TWidth(28,32):40,1.5f);
                        }
                    } else Text(g,T("Włącz, aby wybrać limity","Enable to choose limits"),small,Gray,52,y+9,270);
                    y+=34;
                }
                Rule(g,y);
            }
            Text(g,T("Pokaż zakładkę Zadania","Show Tasks tab"),bold,White,20,y+23,244);
            Toggle(g,Prefs.ShowTasks,y+24);
            Rule(g,y+47);
            Text(g,Note??T("Uruchamiaj z Windows","Start with Windows"),bold,White,20,y+70,260);
            Toggle(g,AutoStart,y+70);
            Rule(g,y+94);
            Text(g,T("Połączenia i modele","Connections and models"),bold,White,20,y+118,265);
            Text(g,"›",bold,White,W-50,y+118,24,true);
            Rule(g,y+141);
            Text(g,T("Widok limitów","Limit display"),bold,White,20,y+165,265);
            Text(g,"›",bold,White,W-50,y+165,24,true);
        }
        void Paint(Graphics g,int h) {
            if (Settings) {
                Text(g,Display ? T("Widok limitów","Limit display") : Connections ?
                    T("Połączenia i modele","Connections and models") : T("Ustawienia","Settings"),bold,White,20,25,268);
                if (!Connections && !Display) {
                    bool en=Prefs.Language=="en";
                    Text(g,"PL",small,en?Gray:White,217,25,32);
                    Text(g,"EN",small,en?White:Gray,262,25,32);
                    Rect(g,White,en?262:217,38,19,1.5f);
                }
            }
            else {
                Text(g,T("Limity","Usage"),bold,Tasks ? Gray : White,21,25,57);
                if (Prefs.ShowTasks) Text(g,T("Zadania","Tasks"),bold,Tasks ? White : Gray,89,25,84);
            }
            Gear(g);
            Rule(g,Header-1);
            if (!Settings) Rect(g,White,Tasks ? 89 : 21,Header-2,Tasks ? TWidth(57,41) : 45,2);
            int visible=h-Header-7,content=Content;
            Scroll=Math.Max(0,Math.Min(Scroll,content-visible));
            g.SetClip(new Rectangle(0,Header,W,visible),CombineMode.Intersect);
            int y=Header-Scroll;
            if (Settings) Options(g,y);
            else if (Tasks) {
                if (content==0) {
                    int cy=Header+visible/2;
                    Text(g,T("Brak aktywnych zadań","No active tasks"),bold,White,21,cy-15,310);
                    Text(g,HookReady ? T("Sprawdź /hooks w sesji Codex","Check /hooks in Codex") : T("Podłącz Codex w ustawieniach","Connect Codex in Settings"),small,Gray,21,cy+10,310);
                }
                foreach (var j in store.Jobs.Where(j=>j.State!=null)) {
                    int height=JobHeight(j);
                    if (y+height>=Header && y<h) DrawJob(g,j,y);
                    y+=height;
                    if (y<Header-Scroll+content) Rule(g,y);
                }
            } else {
                if (Rows.Length==0) {
                    Text(g,T("Wybierz narzędzia","Choose your tools"),bold,White,21,Header+37,306);
                    Text(g,T("Otwórz ustawienia w prawym rogu","Open Settings in the top right"),small,Gray,21,Header+64,306);
                }
                int index=0;
                foreach (Usage u in Rows) {
                    int height=RowHeight(u);
                    if (u.Tool!=Held) {
                        if (y+height>=Header && y<h) DrawUsage(g,u,y);
                        if (index++==Drop && Held!=null) Rect(g,White,19,y+1,W-38,2);
                    }
                    y+=height;
                    if (y<Header-Scroll+content) Rule(g,y);
                }
                if (Held!=null) {
                    if (Drop==index) Rect(g,White,19,y-2,W-38,2);
                    int dy=(int)Math.Max(Header,Math.Min(h-55,DragY-26));
                    Rect(g,Color.Black,16,dy,W-32,53);
                    Logo(g,Held,dy+26);
                    Text(g,Providers.DisplayName(Held),bold,White,52,dy+26,240);
                    Text(g,"↕",bold,Gray,W-54,dy+26,27,true);
                }
            }
            if (content>visible) {
                float thumb=visible*visible/(float)content;
                Rect(g,Color.DimGray,W-8,Header+Scroll*(visible-thumb)/(content-visible),2,thumb);
            }
        }
        void DrawJob(Graphics g,Job j,int y) {
            Logo(g,j.Tool,y+22);
            string title=j.AutoTitle ? T("Sesja ","Session ")+j.Id.Substring(Math.Max(0,j.Id.Length-6)) : j.Title;
            Text(g,title,bold,White,52,y+20,177);
            string state=j.State=="Pracuje" ? T("Pracuje","Working") : j.State=="Zakończone" ?
                T("Zakończone","Completed") : j.State=="Błąd" ? T("Błąd","Error") : j.State;
            Text(g,state,small,j.State=="Błąd" ? Color.Salmon : j.State=="Pracuje" ? White : Gray,230,y+20,102,true);
            string tool = Providers.DisplayName(j.Tool);
            Text(g,tool + (j.Provider==null ? "" : " / "+j.Provider) + "   ·   "+(j.Project ?? Missing),small,Gray,52,y+41,281);
            foreach (var detail in DetailLines(j)) {
                Text(g,detail,small,Gray,52,y+61,281);
                y+=21;
            }
        }
        void DrawUsage(Graphics g,Usage u,int y) {
            var meters=Prefs.Visible(u);
            Logo(g,u.Tool,y+27);
            Text(g,u.Tool=="claude" ? "Claude" : u.Name,bold,White,52,y+26,171);
            bool manual=meters.Any(m=>m.Manual) || (Fable(u) && FableEntry!=null);
            if (manual) Text(g,T("* ręcznie","* manual"),small,Gray,222,y+27,110,true);
            else if (meters.Length==0) {
                if (u.Tool=="opencode" && Backends.Length>0) {
                    foreach (string provider in Backends) {
                        y+=24;
                        Text(g,provider,small,Gray,52,y+24,164);
                        Text(g,Missing,small,Gray,216,y+24,116,true);
                    }
                } else Text(g,u.Connected || (u.Tool=="claude" && store.ClaudeMax.HasValue) ?
                    Missing : T("Niepołączone","Disconnected"),small,Gray,216,y+27,116,true);
            }
            if (Fable(u)) {
                var entry=FableEntry;
                meters=meters.Concat(new[]{entry==null ? new Meter{Label="Fable"} : entry.ToMeter()}).ToArray();
            }
            y+=52;
            foreach(var m in meters) {
                string key=u.Tool=="claude" && m.Label=="Fable" ? "fable" : u.Tool;
                double? amount=Prefs.DisplayPercent(key,m);
                string label=WindowText(m.Label);
                Text(g,label+(m.Manual?" *":""),small,Gray,52,y,80);
                string time=m.Remaining(Read.Now);
                Text(g,time=="Brak danych"?"":T("za ","in ")+time,small,Gray,126,y,95,true);
                Text(g,Prefs.PercentText(key,amount),normal,White,223,y,109,true);
                Rect(g,Line,52,y+14,280,2);
                if(amount.HasValue) Rect(g,White,52,y+14,(float)(2.8*amount.Value),2);
                y+=36;
            }
        }
    }
}
