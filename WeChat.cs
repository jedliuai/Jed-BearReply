using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace BearReply
{
    public enum SnapEdge { None, Left, Right, Top, Bottom }

    internal static class Docking
    {
        static double Clamp(double n,double a,double b) {return Math.Max(a,Math.Min(b,n));}
        public static SnapEdge Pick(Rect chat,Rect box,Point pointer)
        {
            if(chat.IsEmpty) return SnapEdge.None;
            var side=SnapEdge.None;
            double best=Double.PositiveInfinity;
            foreach(SnapEdge edge in new[]{SnapEdge.Left,SnapEdge.Right,SnapEdge.Top,SnapEdge.Bottom})
            {
                bool vertical=edge==SnapEdge.Left || edge==SnapEdge.Right;
                double line=edge==SnapEdge.Left?chat.Left:edge==SnapEdge.Right?chat.Right:edge==SnapEdge.Top?chat.Top:chat.Bottom;
                double along=vertical?pointer.Y:pointer.X;
                if(along<(vertical?chat.Top:chat.Left)-16 || along>(vertical?chat.Bottom:chat.Right)+16) continue;
                double cursor=Math.Abs((vertical?pointer.X:pointer.Y)-line);
                double gap=Math.Min(Math.Abs((vertical?box.Left:box.Top)-line),Math.Abs((vertical?box.Right:box.Bottom)-line));
                // The pointer wins over the far side of the panel at a corner.
                double score=cursor<=26?cursor:gap<=20?gap+28:Double.PositiveInfinity;
                if(score<best) {best=score;side=edge;}
            }
            return side;
        }
        public static double Fraction(Rect chat,SnapEdge edge,Point at)
        {
            return Clamp(edge==SnapEdge.Left || edge==SnapEdge.Right?
                (at.Y-chat.Top)/chat.Height:(at.X-chat.Left)/chat.Width,0,1);
        }

        public static Point Position(Rect chat,Rect work,SnapEdge side,double fraction,Size size,bool folded)
        {
            double w=size.Width,h=size.Height,t=Clamp(fraction,0,1);
            double x=chat.Left+chat.Width*t-(folded?w/2:65);
            double y=chat.Top+chat.Height*t-(folded?h/2:36);
            // Prefer free desktop space. When maximized, keep the panel inside the monitor.
            switch(side)
            {
                case SnapEdge.Left: x=folded?chat.Left-w+15:chat.Left-work.Left>=w?chat.Left-w:chat.Left;break;
                case SnapEdge.Right: x=folded?chat.Right-15:work.Right-chat.Right>=w?chat.Right:chat.Right-w;break;
                case SnapEdge.Top: y=folded?chat.Top-h+15:chat.Top-work.Top>=h?chat.Top-h:chat.Top;break;
                case SnapEdge.Bottom: y=folded?chat.Bottom-15:work.Bottom-chat.Bottom>=h?chat.Bottom:chat.Bottom-h;break;
            }
            return new Point(Clamp(x,work.Left,work.Right-w),Clamp(y,work.Top,work.Bottom-h));
        }
    }

    // Only foreground identity and geometry. No titles, message content or input hooks.
    internal sealed class ChatWindow
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint kind);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Bounds rect);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int id,out Bounds rect,int size);
        readonly int self=Process.GetCurrentProcess().Id;
        int lastPid=-1;
        bool lastChat;
        public bool OwnWindow { get; private set; }
        public static bool Matches(string name)
        {
            return String.Equals(name,"Weixin",StringComparison.OrdinalIgnoreCase) ||
                   String.Equals(name,"WeChat",StringComparison.OrdinalIgnoreCase);
        }
        public Rect Foreground(IntPtr h,double scale)
        {
            int pid;
            GetWindowThreadProcessId(h,out pid);
            OwnWindow=pid==self;
            if(OwnWindow || pid<=0) return Rect.Empty;
            if(pid!=lastPid)
            {
                lastPid=pid;
                lastChat=false;
                try {using(var process=Process.GetProcessById(pid)) lastChat=Matches(process.ProcessName);}
                catch(ArgumentException) {}
                catch(InvalidOperationException) {}
                catch(System.ComponentModel.Win32Exception) {}
            }
            if(!lastChat) return Rect.Empty;
            IntPtr root=GetAncestor(h,3);
            if(root!=IntPtr.Zero && IsWindowVisible(root) && !IsIconic(root)) h=root;
            if(!IsWindowVisible(h) || IsIconic(h)) return Rect.Empty;
            Bounds b;
            if(DwmGetWindowAttribute(h,9,out b,16)!=0 && !GetWindowRect(h,out b)) return Rect.Empty;
            double width=(b.Right-b.Left)/scale,height=(b.Bottom-b.Top)/scale;
            if(width<220 || height<160) return Rect.Empty;
            return new Rect(b.Left/scale,b.Top/scale,width,height);
        }
    }
}
