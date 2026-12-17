using System;
using System.Drawing;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Peek {
    sealed class Dock {
        public string ScreenName { get; set; }
        public bool Left { get; set; }
        public double Fraction { get; set; }
        public Dock() { Fraction = .46; }
        public void Move(Screen screen, Point cursor, float scale) {
            ScreenName = screen.DeviceName;
            Rectangle work = screen.WorkingArea;
            Left = cursor.X < work.Left + work.Width / 2;
            Fraction = Math.Max(0,Math.Min(1,(cursor.Y-work.Top-17*scale)/Math.Max(1,work.Height-34*scale)));
        }
        public Layout Fit(Rectangle area,float dpi,int preferred) {
            float scale = Math.Min(dpi, Math.Min(area.Width / (float)Layout.Width,area.Height / 175f));
            int h = Math.Min(preferred,(int)(area.Height / scale));
            int pixels = (int)Math.Ceiling(h * (double)scale);
            int w = (int)Math.Ceiling(Layout.Width * (double)scale);
            int center = (int)Math.Round(17*scale + Math.Min(1,Math.Max(0,Fraction))*(area.Height-34*scale));
            int y = Math.Max(0,Math.Min(area.Height-pixels,center-pixels/2));
            return new Layout { X = Left ? area.Left : area.Right-w, Y = area.Top+y, Height = h,
                Scale = scale, Anchor = (center-y)/scale, Left = Left };
        }
    }

    sealed class Layout {
        public const int Width = 352;
        public int X,Y,Height;
        public float Anchor,Scale;
        public bool Left;
        public Size Size { get { return new Size((int)Math.Ceiling(Width*(double)Scale),(int)Math.Ceiling(Height*(double)Scale)); } }
        public PointF Local(Point pos) { return new PointF((pos.X-X)/Scale,(pos.Y-Y)/Scale); }
        public bool Grip(PointF p) {
            float x = Left ? p.X : Width-p.X;
            return x >= 0 && x <= 20 && Math.Abs(p.Y-Anchor) <= 17;
        }
    }

    sealed class Surface : IDisposable {
        [StructLayout(LayoutKind.Sequential, Pack=1)]
        struct Blend { public byte Op,Flags,Alpha,Format; }
        [StructLayout(LayoutKind.Sequential)]
        struct Header {
            public int Size,Width,Height;
            public short Planes,Bits;
            public int Compression,Bytes,X,Y,Used,Important;
        }
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Header header,
            uint usage,out IntPtr pixels,IntPtr section,uint offset);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr screen);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr image);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr image);
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool UpdateLayeredWindow(IntPtr window,IntPtr screen,ref Point destination,
            ref Size size,IntPtr source,ref Point origin,int key,ref Blend blend,int flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt,uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int kind,out uint x,out uint y);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point pt);
        public static float Scale(Screen screen) {
            uint x,y;
            IntPtr mon = MonitorFromPoint(screen.Bounds.Location,2);
            return GetDpiForMonitor(mon,0,out x,out y) == 0 ? x/96f : 1;
        }
        // One top-down premultiplied DIB shared by GDI+ and UpdateLayeredWindow.
        IntPtr dc,image,prior;
        Bitmap frame;
        public void Present(IntPtr handle,Layout layout,Renderer renderer,float progress) {
            var origin=new Point();
            var size=layout.Size;
            var target=new Point(layout.X,layout.Y);
            var blend=new Blend { Alpha=255,Format=1 };
            if (frame==null || frame.Size!=size) {
                Dispose();
                dc=CreateCompatibleDC(IntPtr.Zero);
                var header=new Header {Size=40,Width=size.Width,Height=-size.Height,Planes=1,Bits=32};
                IntPtr pixels;
                image=CreateDIBSection(dc,ref header,0,out pixels,IntPtr.Zero,0);
                if (image==IntPtr.Zero) throw new Win32Exception();
                prior=SelectObject(dc,image);
                frame=new Bitmap(size.Width,size.Height,size.Width*4,
                    System.Drawing.Imaging.PixelFormat.Format32bppPArgb,pixels);
            }
            renderer.Frame(layout,progress,frame);
            if (!UpdateLayeredWindow(handle,IntPtr.Zero,ref target,ref size,dc,ref origin,0,ref blend,2))
                throw new Win32Exception();
        }
        public void Dispose() {
            if (frame!=null) { frame.Dispose(); frame=null; }
            if (dc!=IntPtr.Zero) {
                SelectObject(dc,prior);
                DeleteObject(image);
                DeleteDC(dc);
                dc=IntPtr.Zero;
            }
        }
    }

    // Only armed while moving. No global change to Windows timer resolution.
    sealed class FrameClock : System.Threading.WaitHandle {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern Microsoft.Win32.SafeHandles.SafeWaitHandle CreateWaitableTimerEx(
            IntPtr attributes,string name,uint flags,uint access);
        [DllImport("kernel32.dll")]
        static extern bool SetWaitableTimer(Microsoft.Win32.SafeHandles.SafeWaitHandle timer,
            ref long due,int period,IntPtr callback,IntPtr state,bool resume);
        readonly bool ready;
        public FrameClock() {
            SafeWaitHandle=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x100002);
            long due=-80000;
            ready=!SafeWaitHandle.IsInvalid && SetWaitableTimer(SafeWaitHandle,ref due,8,IntPtr.Zero,IntPtr.Zero,false);
        }
        public void Next() {
            if (ready && WaitOne(35)) return;
            if (Surface.DwmFlush()!=0) System.Threading.Thread.Sleep(8);
        }
    }

    sealed class Motion {
        public float Progress { get; private set; }
        public bool Animating { get { return Progress>0 && Progress<1; } }
        public bool Dragging { get; private set; }
        public bool Suppressed { get; private set; }
        long entered = -1, left = -1, last = -1;
        bool expanding;
        public void Grab() {
            Dragging = true;
            expanding = false;
            Progress = 0;
            entered = left = last = -1;
        }
        public void Release() { Dragging = false; Suppressed = true; }
        public bool Tick(long now,bool inside) {
            float dt = last < 0 ? 0 : Math.Min(60,now-last);
            last = now;
            if (Dragging) return false;
            if (!inside) {
                Suppressed = false;
                entered = -1;
                if (left < 0) left = now;
                if (now-left >= 270) expanding = false;
            } else {
                left = -1;
                if (entered < 0) entered = now;
                if (!Suppressed && (Progress > 0 || now-entered >= 125)) expanding = true;
            }
            float before = Progress;
            Progress = Math.Max(0,Math.Min(1,Progress + (expanding ? dt/235f : -dt/185f)));
            return before != Progress;
        }
    }
}
