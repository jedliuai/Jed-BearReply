using System;
using System.IO;
using System.Collections.Generic;
using System.Xml.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.ComponentModel;

namespace BearReply
{
    public class Entry
    {
        public string Title, Text, Image, Icon;
        public bool IsImage { get { return !String.IsNullOrEmpty(Image); } }
        public Entry Clone() { return (Entry)MemberwiseClone(); }
    }

    public class Library
    {
        public double X = Double.NaN, Y = Double.NaN, Width = 362, Height = 482;
        public double Font = 16, Opacity = 0.93;
        public bool FollowWeChat=true, SnapToWeChat=true, IsFolded, TrayTipShown;
        public SnapEdge DockSide=SnapEdge.None;
        public double DockFraction=0.5;
        public List<Entry> Items = new List<Entry>();

        public static Library Defaults()
        {
            var db = new Library();
            db.Items.Add(new Entry { Title="收到消息", Icon="mail", Text="收到啦，我先核对一下具体情况，稍后给你回复。" });
            db.Items.Add(new Entry { Title="确认需求", Icon="bag", Text="方便说一下你想要的数量和交付时间吗？我帮你确认一下安排。" });
            db.Items.Add(new Entry { Title="预约沟通", Icon="globe", Text="今天下午三点方便通话吗？如果有其他合适的时间，也可以告诉我。" });
            return db;
        }

        public Library Copy()
        {
            Library copy = (Library)MemberwiseClone();
            copy.Items = new List<Entry>(Items);
            return copy;
        }

        // Keep the other tab's entries in their existing slots.
        public void Place(Entry original, Entry replacement, int position)
        {
            var group=Items.FindAll(item=>item.IsImage==original.IsImage);
            if(!group.Remove(original)) throw new InvalidOperationException("卡片已被移除");
            group.Insert(position,replacement);
            int j=0;
            for(int i=0;i<Items.Count;i++)
                if(Items[i].IsImage==original.IsImage) Items[i]=group[j++];
        }
    }

    internal sealed class Store
    {
        public readonly string Root;
        readonly string file;
        static readonly XmlSerializer xml = new XmlSerializer(typeof(Library));
        public Store(string path)
        {
            Root = path;
            Directory.CreateDirectory(Path.Combine(Root, "images"));
            file = Path.Combine(Root, "library.xml");
        }

        public Library Read()
        {
            if (!File.Exists(file)) return Library.Defaults();
            using (var s = File.OpenRead(file)) return (Library)xml.Deserialize(s);
        }

        public void Save(Library data)
        {
            string temp = file + ".tmp";
            using (var s = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                xml.Serialize(s, data);
                s.Flush(true);
            }
            if (File.Exists(file)) File.Replace(temp, file, file + ".bak");
            else File.Move(temp, file);
        }

        public string ImagePath(string name)
        {
            if (String.IsNullOrEmpty(name) || Path.GetFileName(name) != name || !name.EndsWith(".png"))
                throw new InvalidDataException("图片名称无效");
            return Path.Combine(Root, "images", name);
        }

        public Entry Import(BitmapSource source, string title)
        {
            Images.CheckSize(source.PixelWidth, source.PixelHeight);
            var entry = new Entry { Image=Guid.NewGuid().ToString("N") + ".png", Title=title };
            string dest = ImagePath(entry.Image);
            try
            {
                using (var stream = File.Create(dest)) Images.WritePng(source, stream);
            }
            catch { File.Delete(dest); throw; }
            return entry;
        }
    }

    internal static class Images
    {
        public static void CheckSize(int w, int h)
        {
            if (w < 1 || h < 1 || (long)w*h > 36000000)
                throw new InvalidDataException("图片过大，请先缩小到 3600 万像素以内。");
        }

        public static void WritePng(BitmapSource src, Stream output)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(src));
            encoder.Save(output);
        }

        public static BitmapSource FromClipboard()
        {
            var png=Clipboard.GetData("PNG") as Stream;
            if(png!=null && png.CanRead)
            {
                try
                {
                    if(png.CanSeek) png.Position=0;
                    return BitmapFrame.Create(png,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                }
                catch(FileFormatException) { }
                catch(NotSupportedException) { }
            }
            var bitmap=Clipboard.GetImage();
            // A 32-bit CF_DIB may have unused alpha bytes filled with zero.
            return bitmap==null ? null : new FormatConvertedBitmap(bitmap,PixelFormats.Bgr32,null,0);
        }

        public static BitmapSource Load(string file, int limit)
        {
            using (var stream = File.OpenRead(file))
            {
                var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                int w = frame.PixelWidth, h = frame.PixelHeight;
                CheckSize(w, h);
                int orientation = 1;
                try
                {
                    var meta = frame.Metadata as BitmapMetadata;
                    if (meta != null && meta.ContainsQuery("/app1/ifd/{ushort=274}"))
                        orientation = Convert.ToInt32(meta.GetQuery("/app1/ifd/{ushort=274}"));
                }
                catch (NotSupportedException) {}
                stream.Position = 0;
                var image = new BitmapImage();
                image.BeginInit();
                image.StreamSource = stream;
                image.CacheOption = BitmapCacheOption.OnLoad;
                if (limit > 0 && Math.Max(w,h) > limit)
                {
                    if (w > h) image.DecodePixelWidth = limit;
                    else image.DecodePixelHeight = limit;
                }
                image.EndInit();
                image.Freeze();
                if (orientation < 2 || orientation > 8) return image;
                var transform = new TransformGroup();
                if (orientation == 2 || orientation == 5 || orientation == 7) transform.Children.Add(new ScaleTransform(-1,1));
                if (orientation == 4) transform.Children.Add(new ScaleTransform(1,-1));
                int angle = new int[] { 0,0,0,180,0,270,90,90,270 }[orientation];
                transform.Children.Add(new RotateTransform(angle));
                var result = new TransformedBitmap(image, transform);
                result.Freeze();
                return result;
            }
        }

        // CF_DIB is bottom-up with DWORD-aligned rows. Flatten alpha on white for older clients.
        public static byte[] Dib(BitmapSource image)
        {
            int w=image.PixelWidth, h=image.PixelHeight, stride=(w*3+3)&~3;
            var src = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
            byte[] result = new byte[checked(40+stride*h)];
            using (var writer = new BinaryWriter(new MemoryStream(result)))
            {
                writer.Write(40); writer.Write(w); writer.Write(h);
                writer.Write((short)1); writer.Write((short)24); writer.Write(0); writer.Write(stride*h);
            }
            var pixels = new byte[w*4*h];
            src.CopyPixels(pixels, w*4, 0);
            for (int y=0; y<h; y++)
            {
                int target=40+(h-1-y)*stride;
                for (int x=0; x<w; x++)
                {
                    int p=(y*w+x)*4, bg=255-pixels[p+3];
                    result[target++]=(byte)(pixels[p]+bg);
                    result[target++]=(byte)(pixels[p+1]+bg);
                    result[target++]=(byte)(pixels[p+2]+bg);
                }
            }
            return result;
        }
    }

    internal static class Pasteboard
    {
        [DllImport("user32.dll", SetLastError=true)] static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll", SetLastError=true)] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll", SetLastError=true)] static extern IntPtr SetClipboardData(uint format, IntPtr handle);
        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr handle);

        static IntPtr Pack(byte[] data)
        {
            IntPtr mem=GlobalAlloc(2, (UIntPtr)data.Length);
            IntPtr buf=GlobalLock(mem);
            if (buf==IntPtr.Zero) { GlobalFree(mem); throw new OutOfMemoryException(); }
            Marshal.Copy(data, 0, buf, data.Length);
            GlobalUnlock(mem);
            return mem;
        }

        public static void Put(IntPtr owner, byte[] data, byte[] png)
        {
            IntPtr primary=Pack(data), extra=IntPtr.Zero;
            try
            {
                if (png!=null) extra=Pack(png);
                for (int i=0; !OpenClipboard(owner); i++)
                {
                    if (i>=9) throw new IOException("剪贴板正忙，请再点一次");
                    Thread.Sleep(16);
                }
                try
                {
                    uint format=png==null ? 13u : 8u;
                    if (!EmptyClipboard() || SetClipboardData(format, primary)==IntPtr.Zero)
                        throw new Win32Exception();
                    primary=IntPtr.Zero; // Windows owns it after SetClipboardData succeeds.
                    if(!IsClipboardFormatAvailable(format)) throw new IOException("剪贴板写入失败，请重试");
                    if (extra!=IntPtr.Zero && SetClipboardData(RegisterClipboardFormat("PNG"), extra)!=IntPtr.Zero)
                        extra=IntPtr.Zero;
                }
                finally { CloseClipboard(); }
            }
            finally
            {
                if (primary!=IntPtr.Zero) GlobalFree(primary);
                if (extra!=IntPtr.Zero) GlobalFree(extra);
            }
        }

        public static byte[] Unicode(string text)
        {
            string normalized=text.Replace("\r\n","\n").Replace("\r","\n").Replace("\n","\r\n");
            return Encoding.Unicode.GetBytes(normalized + "\0");
        }
    }
}
