using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Collections.Generic;
using ShapePath = System.Windows.Shapes.Path;

namespace BearReply
{
    internal static class Look
    {
        internal const string Ink="#182F2C", Muted="#607671", Green="#087966", Accent="#0A806A",
            Tint="#E4F5EF", Paper="#F5F8F7", Line="#E0E9E6", White="#FFFFFF", Red="#B53D38";
        public static readonly FontFamily Face = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
        static readonly Dictionary<string, SolidColorBrush> brushes=new Dictionary<string,SolidColorBrush>();
        public static SolidColorBrush B(string color)
        {
            SolidColorBrush brush;
            if (!brushes.TryGetValue(color, out brush))
            {
                brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
                brush.Freeze(); brushes[color]=brush;
            }
            return brush;
        }

        public static TextBlock Label(string text, double size=14, string color=Ink, bool bold=false)
        {
            return new TextBlock { Text=text, FontFamily=Face, Foreground=B(color), FontSize=size,
                FontWeight=bold ? FontWeights.Bold : FontWeights.Normal, VerticalAlignment=VerticalAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis };
        }
        public static Border Box(string color, double r, UIElement child=null)
        {
            return new Border { Background=B(color), CornerRadius=new CornerRadius(r), Child=child };
        }
        public static StackPanel Row(params UIElement[] items)
        {
            var row = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center };
            foreach (var item in items) row.Children.Add(item);
            return row;
        }
        public static Grid Columns(params double[] widths)
        {
            var g=new Grid();
            foreach (double w in widths)
                g.ColumnDefinitions.Add(new ColumnDefinition { Width=w==0 ? GridLength.Auto :
                    w<0 ? new GridLength(-w,GridUnitType.Star) : new GridLength(w) });
            return g;
        }
        public static void Add(Grid g, UIElement e, int col)
        {
            Grid.SetColumn(e,col); g.Children.Add(e);
        }

        static readonly Dictionary<string,string> icons=new Dictionary<string,string> {
            {"gear","M9 5 A2 2 0 1 0 9 9 A2 2 0 1 0 9 5 M3 7 H7 M11 7 H21 M15 15 A2 2 0 1 0 15 19 A2 2 0 1 0 15 15 M3 17 H13 M17 17 H21"},
            {"fold","M5 6 L12 13 L19 6 M5 18 H19"},
            {"plus","M5 12 H19 M12 5 V19"},
            {"mail","M5 5 H19 Q21 5 21 7 V17 Q21 19 19 19 H5 Q3 19 3 17 V7 Q3 5 5 5 Z M4 7 L12 13 L20 7"},
            {"bag","M4 8 H20 L21 19 Q21 21 19 21 H5 Q3 21 3 19 Z M8 10 V7 A4 4 0 0 1 16 7 V10"},
            {"globe","M2 12 A10 10 0 1 0 22 12 A10 10 0 1 0 2 12 M2 12 H22 M12 2 C6 7 6 17 12 22 C18 17 18 7 12 2"},
            {"reply","M5 4 H19 Q21 4 21 6 V16 Q21 18 19 18 H10 L5 21 V18 Q3 18 3 16 V6 Q3 4 5 4 Z M7 9 H17 M7 13 H13"},
            {"image","M5 3 H19 Q21 3 21 5 V19 Q21 21 19 21 H5 Q3 21 3 19 V5 Q3 3 5 3 Z M3 17 L9 11 L15 17 M13 15 L17 11 L21 15 M14 8 A1 1 0 1 0 16 8 A1 1 0 1 0 14 8"},
            {"dots","M5 12 h0.1 M12 12 h0.1 M19 12 h0.1"},
            {"sort","M8 5 h0.1 M16 5 h0.1 M8 12 h0.1 M16 12 h0.1 M8 19 h0.1 M16 19 h0.1"},
            {"copy","M10 8 H19 Q21 8 21 10 V19 Q21 21 19 21 H10 Q8 21 8 19 V10 Q8 8 10 8 Z M4 16 Q3 16 3 14 V5 Q3 3 5 3 H14 Q16 3 16 5"},
            {"check","M4 13 L9 18 L20 6"},
            {"up","M5 14 L12 7 L19 14"},
            {"down","M5 10 L12 17 L19 10"},
            {"grip","M9 20 L20 9 M15 20 L20 15"},
            {"pin","M8 3 H16 M9 3 L8 10 L5 13 V15 H19 V13 L16 10 L15 3 M12 15 V21"}
        };

        public static Viewbox Icon(string key, double size=18, string color=Muted)
        {
            if (!icons.ContainsKey(key??"")) key="reply";
            var canvas=new Canvas{ Width=24, Height=24 };
            canvas.Children.Add(new ShapePath { Data=Geometry.Parse(icons[key]), Stroke=B(color),
                StrokeThickness=key=="dots" || key=="sort"?3.6:2, StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round,
                StrokeEndLineCap=PenLineCap.Round });
            return new Viewbox { Child=canvas, Width=size, Height=size, VerticalAlignment=VerticalAlignment.Center };
        }

        public static Viewbox Logo(double size)
        {
            var c=new Canvas { Width=64,Height=64 };
            Action<string,string> fill=(path,color)=> c.Children.Add(new ShapePath{Data=Geometry.Parse(path),Fill=B(color)});
            fill("M18 1 H46 Q63 1 63 18 V46 Q63 63 46 63 H18 Q1 63 1 46 V18 Q1 1 18 1", Green);
            fill("M14 28 C4 15 21 5 27 16 Q32 15 37 16 C44 5 60 16 50 28 C58 48 42 51 30 50 L19 55 L20 48 Q7 43 14 28", "#FFF8E3");
            fill("M22 29 A2.5 3 0 1 0 22 35 A2.5 3 0 1 0 22 29 M42 29 A2.5 3 0 1 0 42 35 A2.5 3 0 1 0 42 29 M28 35 Q32 32 36 35 Q36 39 32 39 Q28 39 28 35", Ink);
            return new Viewbox { Width=size,Height=size,Child=c };
        }

        public static void MakeIcon(string path)
        {
            var logo=Logo(128);
            logo.Measure(new Size(128,128)); logo.Arrange(new Rect(0,0,128,128)); logo.UpdateLayout();
            var bmp=new RenderTargetBitmap(128,128,96,96,PixelFormats.Pbgra32); bmp.Render(logo);
            using (var bytes=new MemoryStream())
            using (var writer=new BinaryWriter(File.Create(path)))
            {
                Images.WritePng(bmp,bytes);
                writer.Write(new byte[]{0,0,1,0,1,0,128,128,0,0,1,0,32,0});
                writer.Write((int)bytes.Length); writer.Write(22); writer.Write(bytes.ToArray());
            }
        }

        static ControlTemplate Template()
        {
            var t = new ControlTemplate(typeof(Button));
            var outer=new FrameworkElementFactory(typeof(Border));
            outer.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            outer.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
            outer.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
            var content=new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            outer.AppendChild(content); t.VisualTree=outer;
            return t;
        }
        static readonly ControlTemplate buttonTemplate=Template();
        public static Button Btn(UIElement content, string tip, Action click, string bg="Transparent",
            string hover="#DCECE7", double width=Double.NaN, double height=34)
        {
            var b=new Button { Content=content, Width=width, Height=height, Template=buttonTemplate, Padding=new Thickness(0),
                Background=B(bg), Cursor=Cursors.Hand, Focusable=false, ToolTip=tip, VerticalAlignment=VerticalAlignment.Center };
            ToolTipService.SetInitialShowDelay(b,550);
            b.MouseEnter+=(s,e)=>b.Background=B(hover);
            b.MouseLeave+=(s,e)=>b.Background=B(bg);
            b.IsEnabledChanged+=(s,e)=>b.Opacity=b.IsEnabled ? 1 : 0.35;
            b.Click+=(s,e)=>click();
            return b;
        }
        public static Button Tool(string icon,string tip,Action click)
        {
            return Btn(Icon(icon,20),tip,click,"Transparent","#DFEBE7",32,32);
        }
        public static Button ActionButton(string title, Action click, bool primary, double width=80)
        {
            var button=Btn(Label(title,14,primary ? White : Ink,true),null,click,
                primary?Accent:"#EBF1EF",primary?"#056754":"#DBE8E4",width,38);
            button.Focusable=true;
            return button;
        }
    }
}
