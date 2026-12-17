using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Collections.Generic;
using Microsoft.Win32;

namespace BearReply
{
    internal sealed class PanelDialog : Window
    {
        readonly StackPanel body = new StackPanel();
        readonly TextBlock warning=Look.Label("",13,Look.Red);
        readonly Window parent;
        public bool? StartupChange { get; private set; }
        public PanelDialog(Window owner, string title)
        {
            parent=owner;
            Title="小熊快回 · "+title; FontFamily=Look.Face; FontSize=15;
            Width=414; SizeToContent=SizeToContent.Height; ResizeMode=ResizeMode.NoResize;
            WindowStartupLocation=WindowStartupLocation.Manual;
            Topmost=true; Background=Look.B(Look.White);
            body.Margin=new Thickness(22,18,22,20); Content=body;
            body.Children.Add(Look.Label(title=="外观设置"?"窗口与微信设置":title,20,Look.Ink,true));
            warning.TextWrapping=TextWrapping.Wrap;
            warning.Visibility=Visibility.Collapsed;
            warning.Margin=new Thickness(0,10,0,0);
            PreviewKeyDown+=(s,e)=>{ if(e.Key==Key.Escape) Close(); };
            Loaded+=(s,e)=>{
                Rect work=FloatWindow.WorkArea(owner.Left,owner.Top);
                Left=owner.Left-ActualWidth-8;
                if(Left<work.Left) Left=Math.Min(work.Right-ActualWidth,owner.Left+owner.Width+8);
                Top=Math.Max(work.Top,Math.Min(work.Bottom-ActualHeight,owner.Top+15));
                Activate();
            };
        }

        public bool Open()
        {
            parent.Topmost=false;
            try { return ShowDialog()==true; }
            finally { parent.Topmost=true; }
        }
        void Warn(string message)
        {
            warning.Text=message; warning.Visibility=Visibility.Visible;
        }
        void Caption(string name)
        {
            var label=Look.Label(name,13,Look.Muted,true);
            label.Margin=new Thickness(0,16,0,7);
            body.Children.Add(label);
        }
        TextBox Field(string label,string text,bool multi)
        {
            Caption(label);
            var input=new TextBox { Text=text??"", FontSize=16, Foreground=Look.B(Look.Ink),
                Background=Brushes.Transparent, BorderThickness=new Thickness(0), Padding=new Thickness(0),
                AcceptsReturn=multi, TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,
                VerticalScrollBarVisibility=multi?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled,
                MinHeight=multi?136:23, MaxHeight=multi?166:30, MaxLength=multi?0:80 };
            var frame=Look.Box(Look.Paper,8,input);
            frame.Padding=new Thickness(9); frame.BorderThickness=new Thickness(1); frame.BorderBrush=Look.B(Look.Line);
            input.GotKeyboardFocus+=(s,e)=>frame.BorderBrush=Look.B(Look.Accent);
            input.LostKeyboardFocus+=(s,e)=>frame.BorderBrush=Look.B(Look.Line);
            body.Children.Add(frame);
            return input;
        }
        void Footer(UIElement left,string title,Action save)
        {
            body.Children.Add(warning);
            var grid=Look.Columns(-1,80,10,88);
            grid.Margin=new Thickness(0,20,0,0);
            if(left!=null) Look.Add(grid,left,0);
            Look.Add(grid,Look.ActionButton("取消",Close,false),1);
            Look.Add(grid,Look.ActionButton(title,save,true,88),3);
            body.Children.Add(grid);
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control){ e.Handled=true; save(); }
            };
        }

        public void Edit(Library copy,Entry original,Store store)
        {
            bool fresh=original==null;
            Entry item=fresh ? new Entry { Icon="reply" } : original.Clone();
            if(item.IsImage)
            {
                try
                {
                    var preview=new Image { Source=Images.Load(store.ImagePath(item.Image),720), Height=165,
                        Stretch=Stretch.Uniform, Margin=new Thickness(0,14,0,0) };
                    body.Children.Add(preview);
                }
                catch { Warn("图片文件已丢失或损坏，可以删除后重新添加。"); }
            }
            TextBox title=Field(item.IsImage?"图片名称":"标题（仅自己可见）",item.Title,false);
            TextBox content=item.IsImage?null:Field("回复内容",item.Text,true);
            ContentRendered+=(s,e)=>{title.Focus();title.SelectAll();};
            Button remove=null;
            Action applyOrder=null;
            if(!fresh)
            {
                List<Entry> group=copy.Items.FindAll(i=>i.IsImage==item.IsImage);
                int index=group.IndexOf(original);
                var line=Look.Columns(-1,38,38);
                line.Margin=new Thickness(0,14,0,0);
                var position=Look.Label("",14,Look.Muted);
                Button up=null,down=null;
                Action refresh=()=>{
                    position.Text="显示顺序   "+(index+1)+" / "+group.Count;
                    up.IsEnabled=index>0; down.IsEnabled=index<group.Count-1;
                };
                up=Look.Tool("up","上移",()=>{index--;refresh();});
                down=Look.Tool("down","下移",()=>{index++;refresh();});
                Look.Add(line,position,0);Look.Add(line,up,1);Look.Add(line,down,2);
                body.Children.Add(line); refresh();
                remove=Look.Btn(Look.Label("删除",14,Look.Red),null,()=>{
                    string confirm=item.IsImage?"确定从小熊快回中删除这张图片？原文件不受影响。":"确定删除这条话术？";
                    if(MessageBox.Show(this,confirm,"确认删除",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                    {
                        copy.Items.Remove(original); DialogResult=true;
                    }
                },"Transparent","#FFF0F0",48);
                remove.HorizontalAlignment=HorizontalAlignment.Left;
                applyOrder=()=>copy.Place(original,item,index);
            }
            Footer(remove,"保存",()=>{
                if(content!=null && String.IsNullOrWhiteSpace(content.Text)) {Warn("请先填写回复内容。"); content.Focus();return;}
                item.Title=title.Text.Trim();
                if(content!=null) item.Text=content.Text.Trim();
                if(item.Title=="") item.Title=item.IsImage?"未命名图片":"常用回复";
                if(fresh) copy.Items.Add(item);
                else applyOrder();
                DialogResult=true;
            });
        }

        void SliderLine(string name,double value,double min,double max,string unit,Action<double> change)
        {
            var row=Look.Columns(-1,0); row.Margin=new Thickness(0,20,0,8);
            var label=Look.Label(value+unit,14,Look.Green,true);
            Look.Add(row,Look.Label(name,15,Look.Ink,true),0); Look.Add(row,label,1);
            var slider=new Slider { Minimum=min,Maximum=max,Value=value,IsSnapToTickEnabled=true,TickFrequency=1,
                SmallChange=1, LargeChange=1, Foreground=Look.B(Look.Accent) };
            slider.ValueChanged+=(s,e)=>{label.Text=slider.Value+unit;change(slider.Value);};
            body.Children.Add(row); body.Children.Add(slider);
        }
        void Option(string title,bool initial,Action<bool> change)
        {
            var box=new CheckBox { Content=Look.Label(title,14),IsChecked=initial,
                VerticalContentAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand,Margin=new Thickness(0,13,0,0) };
            box.Click+=(s,e)=>change(box.IsChecked==true);
            body.Children.Add(box);
        }
        public void Settings(Library copy,Action preview)
        {
            SliderLine("窗口不透明度",Math.Round(copy.Opacity*100),60,100,"%",v=>{copy.Opacity=v/100; preview();});
            SliderLine("话术字号",copy.Font,14,23," px",v=>{copy.Font=v;preview();});
            Option("仅微信在前台时显示",copy.FollowWeChat,value=>copy.FollowWeChat=value);
            Option("拖到微信边框，松手吸附成小熊",copy.SnapToWeChat,value=>copy.SnapToWeChat=value);
            bool startup=LoginStart.Enabled;
            Option("开机自启",startup,value=>StartupChange=value==startup?(bool?)null:value);
            var hint=Look.Label("拖动标题或小熊可移动，拖动右下角调整大小。\n托盘图标左键展开，右键设置或彻底退出。",13,Look.Muted);
            hint.LineHeight=22;hint.Margin=new Thickness(0,18,0,0);body.Children.Add(hint);
            var reset=Look.Btn(Look.Label("恢复默认外观",13,Look.Green),null,()=>{
                var defaults=new Library(); copy.Width=defaults.Width;copy.Height=defaults.Height;
                copy.Font=defaults.Font;copy.Opacity=defaults.Opacity;DialogResult=true;
            },"Transparent",Look.Tint,100);
            reset.HorizontalAlignment=HorizontalAlignment.Left;
            Footer(reset,"保存",()=>DialogResult=true);
        }

        public void AddImages(Library copy,Store store)
        {
            Caption("支持 PNG、JPG、BMP，文件可多选。");
            var files=Look.ActionButton("从电脑选择图片",()=>{
                var picker=new OpenFileDialog { Multiselect=true, Filter="图片文件|*.png;*.jpg;*.jpeg;*.bmp" };
                if(picker.ShowDialog(this)!=true) return;
                var added=new List<Entry>();
                try
                {
                    foreach(string path in picker.FileNames)
                        added.Add(store.Import(Images.Load(path,0),System.IO.Path.GetFileNameWithoutExtension(path)));
                    copy.Items.AddRange(added);
                    DialogResult=true;
                }
                catch(Exception ex)
                {
                    foreach(var entry in added) {try{System.IO.File.Delete(store.ImagePath(entry.Image));}catch(IOException){}}
                    Warn("未导入，请检查所选文件。"+ex.Message);
                }
            },true,Double.NaN);
            body.Children.Add(files);
            Action paste=()=>{
                try
                {
                    var image=Images.FromClipboard();
                    if(image==null) {Warn("剪贴板里还没有图片，请先复制图片或截图。");return;}
                    copy.Items.Add(store.Import(image,"截图 "+DateTime.Now.ToString("MM-dd HH.mm")));
                    DialogResult=true;
                }
                catch(Exception ex){Warn("读取失败，请重新截图或选择图片文件。"+ex.Message);}
            };
            var clip=Look.ActionButton("粘贴剪贴板图片   Ctrl + V",paste,false,Double.NaN);
            clip.Margin=new Thickness(0,10,0,0); body.Children.Add(clip);
            body.Children.Add(warning);
            PreviewKeyDown+=(s,e)=>{if(e.Key==Key.V && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;paste();}};
        }
    }
}
