global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Media.Imaging;
global using System.Windows.Input;
global using System.Windows.Interop;
global using static Facet.UI;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;

namespace Facet;
internal static class UI
{
    internal const string Bg="#10141D",Rail="#141A25",Card="#1A2230",Raised="#222D3D",Stroke="#2B3749",
        Ink="#F2F6FB",Muted="#AAB8CC",Dim="#899BB3",Mint="#73E3C5",Gold="#F2C577",Lilac="#C1ABFF",Sky="#89C3FA",
        Coral="#FFA896",Deep="#0D2424",Pine="#17332F",Honey="#352D20",Blue="#1C2C42",Plum="#2A2542";
    internal static readonly Dictionary<string,SolidColorBrush> BrushesByName=new();
    internal static SolidColorBrush Paint(string hex){
        if(!BrushesByName.TryGetValue(hex,out var b)){b=new((Color)ColorConverter.ConvertFromString(hex));b.Freeze();BrushesByName[hex]=b;}
        return b;
    }
    internal static string Accent(Verdict v)=>v switch{
        Verdict.Investigate=>Mint,Verdict.Review or Verdict.Identify=>Gold,Verdict.Base=>Lilac,Verdict.Level or Verdict.Reference=>Sky,_=>Muted};
    internal static string Tint(string a)=>a switch{Mint=>Pine,Gold=>Honey,Lilac=>Plum,Sky=>Blue,_=>Raised};
    internal static string RarityColor(Item i)=>i.Rarity switch{"Unique"=>"#F2A474","Rare"=>Gold,"Magic"=>Sky,"Currency"=>Mint,_=>Ink};
    internal static Thickness M(double left=0,double top=0,double right=0,double bottom=0)=>new(left,top,right,bottom);
    internal static readonly FontFamily Face=new("Segoe UI Variable Text, Segoe UI");
    internal static readonly FontFamily DisplayFace=new("Segoe UI Variable Display, Segoe UI");
    internal static TextBlock Txt(string s,double size=14,string fg=Ink,bool bold=false,bool wrap=false,Thickness? margin=null){
        var t=new TextBlock{Text=s,FontFamily=size>=20?DisplayFace:Face,FontSize=size,Foreground=Paint(fg),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,Margin=margin??new Thickness(),VerticalAlignment=VerticalAlignment.Center};
        if(wrap)t.LineHeight=Round(size*1.43);
        return t;
    }
    internal static TextBlock Symbol(string s,int px,string color=Ink)=>new(){Text=s,FontFamily=new("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=px,Foreground=Paint(color),VerticalAlignment=VerticalAlignment.Center};
    internal static TextBlock Small(string s,string color=Dim,Thickness? margin=null)=>Txt(s.ToUpperInvariant(),11.5,color,true,false,margin);
    internal static T AddTo<T>(this T e,Panel p) where T:UIElement {p.Children.Add(e);return e;}
    internal static StackPanel Stack(params UIElement[] es){var s=new StackPanel();foreach(var e in es)s.Children.Add(e);return s;}
    internal static StackPanel Row(params UIElement[] es){var s=Stack(es);s.Orientation=Orientation.Horizontal;s.VerticalAlignment=VerticalAlignment.Center;return s;}
    internal static Border Box(UIElement? e,string bg=Card,double rad=10,Thickness? padding=null,Thickness? margin=null,string? outline=null){
        return new Border{Child=e,Background=Paint(bg),CornerRadius=new(rad),Padding=padding??new(),Margin=margin??new(),
            BorderThickness=new(outline==null?0:1),BorderBrush=outline==null?null:Paint(outline)};
    }
    // A positive number gives a fixed width, zero fits content, and negative widths share available space.
    internal static Grid Cols(params (double w,UIElement e)[] elements){
        var g=new Grid();int i=0;
        foreach(var (w,e) in elements){
            g.ColumnDefinitions.Add(new ColumnDefinition{Width=w<0?new(-w,GridUnitType.Star):w==0?GridLength.Auto:new(w)});
            Grid.SetColumn(e,i++);g.Children.Add(e);
        }return g;
    }
    internal static Grid Rows(params (double h,UIElement e)[] elements){
        var g=new Grid();int i=0;
        foreach(var (h,e) in elements){
            g.RowDefinitions.Add(new RowDefinition{Height=h<0?new(-h,GridUnitType.Star):h==0?GridLength.Auto:new(h)});
            Grid.SetRow(e,i++);g.Children.Add(e);
        }return g;
    }
    internal static Border Dot(string color=Mint,double d=7,Thickness? margin=null)=>new(){Background=Paint(color),Width=d,Height=d,CornerRadius=new(d),VerticalAlignment=VerticalAlignment.Center,Margin=margin??M(0,0,8)};
    internal static Border Pill(string s,string color=Mint){
        var b=Box(Txt(s,12,color,true),Tint(color),6,M(9,4,9,5));b.HorizontalAlignment=HorizontalAlignment.Left;b.VerticalAlignment=VerticalAlignment.Center;return b;}
    internal static Border Line(Thickness? margin=null)=>new(){Height=1,Background=Paint(Stroke),Margin=margin??new()};
    internal static Border Spacer(int width)=>new(){Width=width};
    static readonly Lazy<ControlTemplate> ButtonTemplate=new(()=>(ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
        <Border x:Name="back" Background="{TemplateBinding Background}" CornerRadius="7" BorderThickness="{TemplateBinding BorderThickness}" BorderBrush="{TemplateBinding BorderBrush}" Padding="{TemplateBinding Padding}">
        <Grid>
        <ContentPresenter VerticalAlignment="{TemplateBinding VerticalContentAlignment}" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"/>
        </Grid>
        </Border>
        <ControlTemplate.Triggers>
        <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="back" Property="BorderBrush" Value="#90D9FC"/></Trigger>
        <Trigger Property="IsPressed" Value="True"><Setter TargetName="back" Property="Opacity" Value=".72"/></Trigger>
        <Trigger Property="IsEnabled" Value="False"><Setter TargetName="back" Property="Opacity" Value=".4"/></Trigger>
        </ControlTemplate.Triggers>
        </ControlTemplate>
        """));
    internal static Button Btn(string label,Action on,string bg=Raised,string fg=Ink,string? glyph=null,Thickness? margin=null,string? tip=null){
        var content=Row();
        if(glyph!=null){Symbol(glyph,14,fg).AddTo(content);if(label!="")Spacer(8).AddTo(content);}
        if(label!="")Txt(label,13,fg,true).AddTo(content);
        var b=ButtonOf(content,on,bg,M(12,7,12,8),margin,tip??label);
        b.HorizontalContentAlignment=HorizontalAlignment.Center;return b;
    }
    internal static Button ButtonOf(UIElement content,Action on,string bg,Thickness? padding=null,Thickness? margin=null,string? tip=null){
        Button b=new(){Content=content,Background=Paint(bg),Foreground=Paint(Ink),Template=ButtonTemplate.Value,
            BorderThickness=new(1),BorderBrush=Paint("#00000000"),Padding=padding??M(),Margin=margin??M(),HorizontalContentAlignment=HorizontalAlignment.Stretch,Cursor=Cursors.Hand,
            VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,ToolTip=tip};
        System.Windows.Automation.AutomationProperties.SetName(b,tip??"Option");
        b.Click+=(_,_)=>on();
        b.MouseEnter+=(_,_)=>{b.Background=Paint(bg switch {Mint=>"#9DF1D8",Pine=>"#20443F",Raised=>"#303E52",_=>Card});b.BorderBrush=Paint(bg==Mint?Mint:"#43536A");};
        b.MouseLeave+=(_,_)=>{b.Background=Paint(bg);b.BorderBrush=Paint("#00000000");};
        return b;
    }
    static readonly Lazy<Style> ScrollStyle=new(()=>(Style)XamlReader.Parse("""
      <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
        <Setter Property="Width" Value="11"/>
        <Setter Property="Template">
          <Setter.Value>
            <ControlTemplate TargetType="ScrollBar">
              <Grid Background="Transparent">
                <Track x:Name="PART_Track" IsDirectionReversed="true" Orientation="Vertical">
                  <Track.DecreaseRepeatButton><RepeatButton Command="ScrollBar.PageUpCommand" Opacity="0"/></Track.DecreaseRepeatButton>
                  <Track.Thumb><Thumb MinHeight="22" Background="#41516A"><Thumb.Template>
                   <ControlTemplate TargetType="Thumb">
                     <Border Background="Transparent"><Border x:Name="slider" Margin="3,0,2,0" Background="{TemplateBinding Background}" CornerRadius="3"/></Border>
                     <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="slider" Property="Background" Value="#7E93AF"/></Trigger></ControlTemplate.Triggers>
                   </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                  <Track.IncreaseRepeatButton><RepeatButton Command="ScrollBar.PageDownCommand" Opacity="0"/></Track.IncreaseRepeatButton>
                </Track>
              </Grid>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Style>
      """));
    internal static ScrollViewer Scroll(UIElement e){
        var sv=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=e,CanContentScroll=false,PanningMode=PanningMode.VerticalOnly};
        sv.Resources.Add(typeof(ScrollBar),ScrollStyle.Value);return sv;
    }
    internal static FrameworkElement Gem(double size=36){
        var art=new Canvas{Width=64,Height=64};
        foreach(var (points,color) in new (string,string)[]{
            ("M3,24 L15,8 L26,24Z","#65BEBE"),("M15,8 L32,5 L26,24Z","#ACFFE2"),
            ("M32,5 L48,9 L26,24Z","#65E6C1"),("M48,9 L60,24 L26,24Z","#39A5A9"),
            ("M3,24 L26,24 L32,60Z","#257D93"),("M26,24 L45,24 L32,60Z","#65E6C1"),
            ("M45,24 L60,24 L32,60Z","#3597A1"),("M48,9 L45,24 L60,24Z","#239489")}){
            var path=new System.Windows.Shapes.Path{Data=Geometry.Parse(points),Fill=Paint(color),Stroke=Paint(Bg),StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round};
            art.Children.Add(path);
        }
        return new Viewbox{Child=art,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
    }
    internal static void WriteIcon(string file,Func<int,FrameworkElement>? render=null){
        using var buffer=new MemoryStream();using var w=new BinaryWriter(buffer);
        int[] sizes=[16,24,32,48,64,128,256];
        w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
        int offset=6+sizes.Length*16;
        List<byte[]> images=new();
        foreach(var size in sizes){
            var el=render?.Invoke(size)??Gem(size);el.Measure(new Size(size,size));el.Arrange(new Rect(0,0,size,size));el.UpdateLayout();
            var img=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);img.Render(el);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));using var bytes=new MemoryStream();enc.Save(bytes);images.Add(bytes.ToArray());
            w.Write((byte)size);w.Write((byte)size);w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)32);w.Write((int)bytes.Length);w.Write(offset);
            offset+=(int)bytes.Length;
        }
        foreach(var raw in images)w.Write(raw);
        File.WriteAllBytes(file,buffer.ToArray());
    }
    internal static void Dark(Window window){
        window.Background=Paint(Bg);window.FontFamily=Face;window.Foreground=Paint(Ink);window.UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(window,TextFormattingMode.Display);
        if(File.Exists(Settings.Data("Facet.ico")))window.Icon=BitmapFrame.Create(new Uri(Settings.Data("Facet.ico")));
        window.SourceInitialized+=(_,_)=>{int value=1;DwmSetWindowAttribute(new WindowInteropHelper(window).Handle,20,ref value,4);};
    }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int id,ref int value,int bytes);
}
