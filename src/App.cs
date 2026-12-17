using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Timer = System.Windows.Forms.Timer;

namespace Peek {
    static class App {
        [STAThread]
        public static void Main() {
            bool first;
            using (var mutex = new Mutex(true,@"Local\UasgePeek.Window",out first)) {
                if (!first) {
                    var prefs=Preferences.Load(PanelWindow.OptionsFile);
                    MessageBox.Show(prefs.T("UasgePeek już działa. Zamknij poprzednią wersję z zasobnika.",
                        "UasgePeek is already running. Quit the previous version from the system tray."),"UasgePeek");
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var panel = new PanelWindow(false)) Application.Run(panel);
            }
        }
    }

    sealed class PanelWindow : Form {
        static readonly string Settings = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),"UasgePeek","dock.json");
        internal static readonly string OptionsFile=Path.Combine(Path.GetDirectoryName(Settings),"preferences.json");
        readonly Surface surface=new Surface();
        readonly Store store = new Store();
        readonly Motion motion = new Motion();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Timer frames = new Timer { Interval=15 };
        readonly Timer refresh = new Timer { Interval=30000 };
        readonly Renderer renderer;
        readonly bool test;
        Dock dock = new Dock();
        Layout layout;
        NotifyIcon tray;
        long nextCodex,nextPlan,nextSessions;
        bool queryingPlan,queryingSessions,editing;
        int pacing,posted;
        volatile bool animate;
        string pressed;
        float startY;
        long lastMove;
        bool changingOrder { get { return pressed!=null; } }
        bool fetching, repositioning;
        float offset;
#if TEST
        internal Point? SimulatedPointer { get; set; }
        Point Pointer { get { return test && SimulatedPointer.HasValue ? SimulatedPointer.Value : System.Windows.Forms.Cursor.Position; } }
        public bool IsTasks { get { return renderer.Tasks; } }
        public float Progress { get { return motion.Progress; } }
        public Renderer Panel { get { return renderer; } }
        public readonly System.Collections.Generic.List<double> Times=new System.Collections.Generic.List<double>();
        public Layout Current { get { return layout; } }
#else
        Point Pointer { get { return System.Windows.Forms.Cursor.Position; } }
#endif
        public PanelWindow(bool testing) {
            test = testing;
            if (!test) {
                try { dock = new JavaScriptSerializer().Deserialize<Dock>(File.ReadAllText(Settings)) ?? dock; }
                catch (Exception) { dock = new Dock(); }
            }
            renderer = new Renderer(store,test ? new Preferences() : Preferences.Load(OptionsFile));
            if (!test) ReadConnections();
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            Text = "UasgePeek";
            Place();
            Bounds = new Rectangle(new Point(layout.X,layout.Y),layout.Size);
            frames.Tick += delegate { Step(); };
            refresh.Tick += delegate {
                store.Expire(Read.Now);
                if (motion.Progress > 0) { RefreshData(); Poll(); }
            };
        }
        protected override CreateParams CreateParams {
            get {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x08000000 | 0x80; // LAYERED | NOACTIVATE | TOOLWINDOW
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        void Place() {
            var screen = Screen.AllScreens.FirstOrDefault(x => x.DeviceName == dock.ScreenName) ?? Screen.PrimaryScreen;
            var next=dock.Fit(screen.WorkingArea,Surface.Scale(screen),renderer.Preferred);
            // Keep the tab strip in place on resize while preserving the original edge anchor.
            if (layout!=null && motion.Progress==1 && layout.X==next.X && layout.Scale==next.Scale) {
                float anchor=next.Y+next.Anchor*next.Scale;
                int low=(int)Math.Ceiling(anchor-(next.Height-17)*next.Scale);
                int high=(int)Math.Floor(anchor-17*next.Scale);
                next.Y=Math.Max(screen.WorkingArea.Top,Math.Min(screen.WorkingArea.Bottom-next.Size.Height,
                    Math.Max(low,Math.Min(high,layout.Y))));
                next.Anchor=(anchor-next.Y)/next.Scale;
            }
            layout=next;
        }
        void Render() {
            if (repositioning || IsDisposed) return;
            repositioning = true;
            try {
                surface.Present(Handle,layout,renderer,motion.Progress);
#if TEST
                if (motion.Progress>0) Times.Add(clock.Elapsed.TotalMilliseconds);
#endif
            } finally { repositioning = false; }
        }
        void RefreshData() {
            if (motion.Dragging || changingOrder) return;
            Place();
            Render();
        }
        void Post(Action action) {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); }
            catch (InvalidOperationException) {}
        }
        void Poll() {
            if (test || renderer.Settings) return;
            if (renderer.Tasks && renderer.Prefs.ShowTasks) {
                if (queryingSessions || Read.Now<nextSessions) return;
                queryingSessions=true;
                ThreadPool.QueueUserWorkItem(delegate {
                    System.Collections.Generic.List<Signal> result=null;
                    try { result=Codex.Sessions(); } catch(Exception) {}
                    Post(delegate {
                        queryingSessions=false;
                        nextSessions=Read.Now+20;
                        store.SyncCodex(result,Read.Now);
                        RefreshData();
                    });
                });
                return;
            }
            if (renderer.Prefs.Order.Contains("codex")) Fetch();
            if (renderer.Prefs.Order.Contains("claude") && !queryingPlan && Read.Now>=nextPlan) {
                queryingPlan=true;
                ThreadPool.QueueUserWorkItem(delegate {
                    bool? max=null;
                    try { max=ClaudePlan.Fetch(); } catch(Exception) {}
                    Post(delegate {
                        queryingPlan=false;
                        nextPlan=Read.Now+300;
                        store.ClaudeMax=max;
                        RefreshData();
                    });
                });
            }
        }
        void Fetch() {
            if (test || fetching || Read.Now < nextCodex) return;
            fetching = true;
            ThreadPool.QueueUserWorkItem(delegate {
                Meter[] result = null;
                try { result = Codex.Fetch(); } catch (Exception) {}
                Post(delegate {
                    fetching = false;
                    nextCodex = Read.Now+(result==null ? 45 : 300);
                    store.SetUsage("codex",result!=null,result,Read.Now);
                    RefreshData();
                });
            });
        }
        protected override void OnShown(EventArgs e) {
            base.OnShown(e);
            Render();
            if (test) return;
            var menu = new ContextMenuStrip();
            menu.Items.Add(T("Zakończ UasgePeek","Quit UasgePeek"),null,delegate { Close(); });
            tray = new NotifyIcon { Text = "UasgePeek", Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
                ContextMenuStrip = menu, Visible = true };
            Bridge.Listen(s => Post(delegate { store.Accept(s,Read.Now); RefreshData(); }));
            refresh.Start();
            Poll();
        }
        string T(string pl,string en) { return renderer.Prefs.T(pl,en); }
        void SaveChoices() {
            if(test) return;
            try { renderer.Prefs.Save(OptionsFile); }
            catch(Exception) { renderer.Note=T("Nie zapisano ustawień","Could not save settings"); }
        }
        void ReadConnections() {
            renderer.AutoStart=Startup.Enabled();
            renderer.HookReady=Setup.Installed(Setup.HooksFile,Setup.Helper);
            renderer.ClaudeReady=Setup.Installed(Setup.FileFor("claude"),Setup.Helper,"claude");
            renderer.GeminiReady=Setup.Installed(Setup.FileFor("gemini"),Setup.Helper,"gemini");
        }
        void Connect() {
            if(test) return;
            string tool=renderer.Choice;
            try {
                if (tool=="startup") {
                    renderer.AutoStart=Startup.Configure(Startup.FileName,Application.ExecutablePath,!renderer.AutoStart);
                    return;
                }
                if (tool=="manual") {
                    editing=true;
                    try {
                        Capture=false;
                        using(var form=new Manual(renderer.Prefs)) {
                            if (form.ShowDialog(this)==DialogResult.OK) renderer.Note=T("Zapisano zmiany","Changes saved");
                        }
                    } finally { editing=false; }
                    return;
                }
                string file=Setup.FileFor(tool);
                bool on=!Setup.Installed(file,Setup.Helper,tool);
                Setup.Connect(file,Setup.Helper,on,tool);
                ReadConnections();
                if (on) {
                    renderer.Prefs.ShowTasks=true;
                    if (!renderer.Prefs.Order.Contains(tool)) renderer.Prefs.Toggle(tool);
                    nextSessions=nextPlan=nextCodex=0;
                }
                renderer.Note=!on ? T("Odłączono zdarzenia","Hooks disconnected") :
                    tool=="codex" ? T("Zatwierdź hooki w Codex lub /hooks","Approve hooks in Codex or /hooks") :
                    tool=="claude" && !Setup.StatusLineOwned(file) ? T("Zachowano własną linię statusu","Kept your custom status line") :
                    T("Uruchom nową sesję agenta","Start a new agent session");
            } catch(FileNotFoundException) { renderer.Note=T("Brakuje pliku peek.exe","Missing peek.exe"); }
              catch(UnauthorizedAccessException) { renderer.Note=T("Brak dostępu do konfiguracji","Cannot access configuration"); }
              catch(InvalidOperationException) { renderer.Note=T("Hooki wyłączone w ustawieniach","Hooks disabled in settings"); }
              catch(Exception) { renderer.Note=tool=="startup"?T("Błąd autostartu","Startup failed"):T("Sprawdź ustawienia i ścieżkę","Check your settings and paths"); }
        }
        // Wait off the UI thread, with at most one frame request in flight.
        void ScheduleFrame() {
            animate=true;
            if (Interlocked.Exchange(ref pacing,1)!=0) return;
            ThreadPool.QueueUserWorkItem(delegate {
                do {
                    using (var pulse=new FrameClock())
                    while (animate) {
                        pulse.Next();
                        if (!animate || Interlocked.Exchange(ref posted,1)!=0) continue;
                        Post(delegate {
                            Interlocked.Exchange(ref posted,0);
                            if (animate) Step();
                        });
                    }
                    Interlocked.Exchange(ref pacing,0);
                } while(animate && Interlocked.Exchange(ref pacing,1)==0);
            });
        }
        void Step() {
            if (editing || motion.Dragging) { animate=false; return; }
            if (changingOrder) {
                animate=false;
                if (renderer.Held!=null && clock.ElapsedMilliseconds-lastMove>35) Reorder();
                return;
            }
            bool inside = Surface.WindowFromPoint(Pointer) == Handle;
            float before=motion.Progress;
            if (motion.Tick(clock.ElapsedMilliseconds,inside)) {
                if (before==0) Poll();
                Render();
            }
            animate=motion.Animating;
            if (animate) { frames.Stop(); ScheduleFrame(); }
            else if (!inside && motion.Progress==0) frames.Stop();
            else {
                frames.Interval=motion.Progress==1 && inside ? 65 : 15;
                frames.Start();
            }
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            if (changingOrder) { Reorder(); return; }
            if (motion.Dragging) {
                var point = Pointer;
                var screen = Screen.FromPoint(point);
                float scale = Surface.Scale(screen);
                point.Y -= (int)Math.Round(offset*scale);
                dock.Move(screen,point,scale);
                Place();
                Render();
            } else if (!frames.Enabled && !animate) { frames.Interval=15; frames.Start(); Step(); }
        }
        void Reorder() {
            var p=layout.Local(Pointer);
            if (renderer.Held==null && Math.Abs(p.Y-startY)<5) return;
            renderer.Held=pressed;
            renderer.DragY=p.Y;
            if (clock.ElapsedMilliseconds-lastMove>=30) {
                if (p.Y<68) renderer.Scroll=Math.Max(0,renderer.Scroll-10);
                else if (p.Y>layout.Height-20) renderer.Scroll+=10;
                lastMove=clock.ElapsedMilliseconds;
            }
            renderer.Drop=renderer.Destination(p.Y);
            Render();
        }
        void EndOrder(bool commit) {
            if (!changingOrder) return;
            if (commit && renderer.Held!=null) {
                renderer.Prefs.Move(pressed,renderer.Drop);
                SaveChoices();
            }
            pressed=renderer.Held=null;
            renderer.Drop=-1;
            Capture=false;
            RefreshData();
            frames.Start();
        }
        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var p = layout.Local(Pointer);
            if (motion.Progress < .5f || (layout.Grip(p) && (p.X<9 || p.X>Peek.Layout.Width-9))) {
                offset = Math.Max(-15,Math.Min(15,p.Y-layout.Anchor));
                motion.Grab();
                Capture = true;
                Render();
            } else if (renderer.Tab(p.X,p.Y)) {
                if (renderer.Settings && !test) {
                    if (p.X>=202 && p.X<298) {
                        SaveChoices();
                        if (tray!=null) tray.ContextMenuStrip.Items[0].Text=T("Zakończ UasgePeek","Quit UasgePeek");
                    } else ReadConnections();
                }
                RefreshData(); Poll();
            } else if (renderer.Option(p.X,p.Y,Connect)) {
                SaveChoices(); RefreshData();
            } else {
                pressed=renderer.HitRow(p.Y);
                if (pressed!=null) {
                    startY=p.Y; Capture=true;
                    frames.Interval=35; frames.Start();
                }
            }
        }
        void EndDrag() {
            if (!motion.Dragging) return;
            motion.Release();
            Capture = false;
            if (!test) {
                try {
                    Directory.CreateDirectory(Path.GetDirectoryName(Settings));
                    File.WriteAllText(Settings,new JavaScriptSerializer().Serialize(dock));
                } catch (IOException) {} catch (UnauthorizedAccessException) {}
            }
            frames.Start();
        }
        protected override void OnMouseUp(MouseEventArgs e) { EndOrder(true); base.OnMouseUp(e); EndDrag(); }
        protected override void OnMouseCaptureChanged(EventArgs e) {
            base.OnMouseCaptureChanged(e);
            if (!Capture) { EndOrder(Control.MouseButtons==MouseButtons.None); EndDrag(); }
        }
        protected override void OnMouseWheel(MouseEventArgs e) {
            base.OnMouseWheel(e);
            if (motion.Progress > .8f) {
                renderer.Scroll -= e.Delta/3;
                Render();
            }
        }
        protected override void WndProc(ref Message m) {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } // MA_NOACTIVATE
            base.WndProc(ref m);
            if ((m.Msg == 0x7e || m.Msg == 0x2e0 || m.Msg == 0x1a) && !repositioning && renderer != null)
                Post(RefreshData);
        }
        protected override void Dispose(bool disposing) {
            if (disposing) {
                if (tray != null) {
                    tray.Visible = false;
                    tray.ContextMenuStrip.Dispose();
                    tray.Icon.Dispose();
                    tray.Dispose(); tray = null;
                }
                animate=false;
                frames.Dispose(); refresh.Dispose(); surface.Dispose(); renderer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
