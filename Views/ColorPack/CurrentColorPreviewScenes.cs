using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Data;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AnikiVisualPackCreator.Localization;
using Image=System.Windows.Controls.Image;
using Shape=System.Windows.Shapes.Shape;
namespace AnikiVisualPackCreator;

// Illustrative data and artwork, but real palette resources and measured theme layouts.
// Coordinates follow the 1920x1080 reference captures. No screenshot is used as a color layer.
internal sealed class CurrentColorPreviewScenes
{
    internal static readonly string[] Ids={"Mes jeux","Mes jeux bandeau","Accueil","Bibliothèque","Profil","Réglages","Store","Packs","Amis","Social","Messages","Vocal","Serveurs","Panneaux","Fiche de jeu"};
    internal static string Label(string id)=>LocalizationService.Get(id switch{
        "Mes jeux"=>"CreatorMyGames","Mes jeux bandeau"=>"SceneMyGamesStrip",
        "Bibliothèque"=>"CreatorLibrary","Accueil"=>"CreatorHome","Profil"=>"CreatorProfile","Réglages"=>"CreatorSettings","Store"=>"CreatorStore","Packs"=>"ScenePacks",
        "Amis"=>"SceneFriendProfile","Social"=>"SceneSocialFriends","Messages"=>"SceneMessages","Vocal"=>"SceneVoicePreview","Serveurs"=>"SceneServersPreview","Panneaux"=>"SceneMainMenu","Raccourcis"=>"SceneShortcuts",_=>"CreatorDetails"});
    static string L(string text)=>CreatorPreviewText.Get(text);
    readonly Canvas root=new(){Width=1920,Height=1080,ClipToBounds=true,Background=Brushes.Black};
    static BitmapImage? artwork;
    static readonly BitmapImage[] covers=Enumerable.Range(1,10).Select(i=>{
        var image=new BitmapImage(new Uri($"pack://application:,,,/AnikiPackCreator;component/Assets/Covers/{i}.jpg"));image.Freeze();return image;
    }).ToArray();
    static readonly string[] games={"Oblivion Remastered","Mario & Luigi: Superstar Saga","Metro: Last Light Redux","Yakuza 0","Skull and Bones","The Witcher 3: Wild Hunt","Metal Gear Solid V","Mafia: Definitive Edition","Sifu","Assassin’s Creed IV: Black Flag"};
    static Brush B(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    static void Resource(FrameworkElement element,DependencyProperty property,string key)
    {
        element.SetResourceReference(property,key);
        ExpertPreviewTarget.SetKeys(element,(ExpertPreviewTarget.GetKeys(element)+" "+key).Trim());
    }
    T Put<T>(T element,double x,double y,double width,double height) where T:FrameworkElement
    {Canvas.SetLeft(element,x);Canvas.SetTop(element,y);element.Width=width;element.Height=height;RenderOptions.SetBitmapScalingMode(element,BitmapScalingMode.Fant);root.Children.Add(element);return element;}
    Border Box(double x,double y,double w,double h,string? fill=null,string? border=null,double thickness=1,double radius=18,double opacity=1)
    {
        var box=Put(new Border{CornerRadius=new CornerRadius(radius),BorderThickness=new Thickness(border==null?0:thickness),Opacity=opacity},x,y,w,h);
        if(fill!=null)Resource(box,Border.BackgroundProperty,fill);
        if(border!=null)Resource(box,Border.BorderBrushProperty,border);
        return box;
    }
    TextBlock Text(string value,double x,double y,double w,double size=21,string brush="TextBrush",bool bold=false,double opacity=1)
    {
        var text=Put(new TextBlock{Text=value.StartsWith("Player ")&&value.Length==8?L("Player")+value[6..]:string.Join(" · ",value.Split(" · ").Select(L)),FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            FontFamily=AnikiVisualPackCreator.Infrastructure.UiFont.Family,TextTrimming=TextTrimming.CharacterEllipsis,Opacity=opacity},x,y,w,size*1.6);
        Resource(text,TextBlock.ForegroundProperty,brush);return text;
    }
    Border Art(double x,double y,double w,double h,int variant=0,double opacity=1,double radius=16,bool wallpaper=false)
    {
        artwork??=new BitmapImage(new Uri("pack://application:,,,/AnikiPackCreator;component/Assets/ColorPackPreviewBackground.jpeg"));
        var image=new ImageBrush(wallpaper?artwork:covers[Math.Abs(variant)%covers.Length]){Stretch=Stretch.UniformToFill};RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.Fant);
        var frame=Box(x,y,w,h,opacity:opacity,radius:radius);frame.Background=image;return frame;
    }
    void Fade(double x,double y,double w,double h,string color="OverlayMenu_Mid",bool horizontal=false)
    {
        var fade=Box(x,y,w,h,radius:0);
        fade.SetResourceReference(FrameworkElement.TagProperty,color);
        ExpertPreviewTarget.SetKeys(fade,color);
        var brush=new SolidColorBrush();
        BindingOperations.SetBinding(brush,SolidColorBrush.ColorProperty,new System.Windows.Data.Binding(nameof(FrameworkElement.Tag)){Source=fade});
        fade.Background=brush;
        var mask=new LinearGradientBrush(Colors.Transparent,Colors.White,horizontal?0:90);
        fade.OpacityMask=mask;
    }
    void Avatar(double x,double y,double diameter=58,string border="TextBrush")
    {
        var face=Put(new Ellipse{StrokeThickness=2,Fill=B("#24374B")},x,y,diameter,diameter);Resource(face,Shape.StrokeProperty,border);
        Put(new Ellipse{Fill=B("#AEC5DA")},x+diameter*.35,y+diameter*.18,diameter*.30,diameter*.34);
        Put(new Ellipse{Fill=B("#AEC5DA")},x+diameter*.22,y+diameter*.55,diameter*.56,diameter*.30);
    }
    void Backdrop(double artOpacity=.15)
    {
        Box(0,0,1920,1080,"SecondaryViewBackground",radius:0);Art(0,80,1920,1000,opacity:artOpacity,radius:0,wallpaper:true);
    }
    static readonly string[] MainTabs={"Home","My games","Library","Apps","Social","Store","Settings"};
    static readonly double[] MainTabXs={537,650,800,939,1049,1200,1315};
    static double Measure(string text,double size,bool bold=false)=>new FormattedText(L(text),CultureInfo.CurrentUICulture,System.Windows.FlowDirection.LeftToRight,
        new Typeface(AnikiVisualPackCreator.Infrastructure.UiFont.Family,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),size,Brushes.White,1).WidthIncludingTrailingWhitespace;
    // Text centred on a point, reduced when a language needs more room
    TextBlock Fit(string text,double size,double cx,double cy,double max,string brush="TextBrush",bool bold=true)
    {
        var width=Measure(text,size,bold);if(width>max)size*=max/width;
        var block=Text(text,cx-max/2-3,cy-size*.67,max+6,size,brush,bold);block.TextAlignment=TextAlignment.Center;return block;
    }
    // Text on artwork stays white in the theme, whatever the palette
    TextBlock White(string text,double x,double y,double w,double size,bool bold=false,double opacity=1)
    {
        var block=Text(text,x,y,w,size,"TextBrush",bold,opacity);block.Foreground=Brushes.White;ExpertPreviewTarget.SetKeys(block,"");return block;
    }
    // Theme shades are built from several palette colours, so the stops stay bound to them
    Border Shade(double x,double y,double w,double h,string brush,string key,double radius=0)
    {
        var shade=(Border)XamlReader.Parse($"<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><Border.Background>{brush}</Border.Background></Border>");
        shade.CornerRadius=new CornerRadius(radius);ExpertPreviewTarget.SetKeys(shade,key);return Put(shade,x,y,w,h);
    }
    static string Stops(params (string Key,double Offset)[] stops)=>string.Concat(stops.Select(s=>
        $"<GradientStop Color='{(s.Key.StartsWith('#')?s.Key:"{DynamicResource "+s.Key+"}")}' Offset='{s.Offset.ToString(CultureInfo.InvariantCulture)}'/>"));
    static string Linear(string start,string end,params (string,double)[] stops)=>$"<LinearGradientBrush StartPoint='{start}' EndPoint='{end}'>{Stops(stops)}</LinearGradientBrush>";
    // Controller hints laid out from the right edge, so longer translations keep their place
    void ButtonHints(double right,double cy,params (string Label,string[] Keys)[] hints)
    {
        foreach(var (label,keys) in hints){
            var w=Measure(label,18);Text(label,right-w,cy-12,w+6,18);right-=w+10;
            for(int i=keys.Length-1;i>=0;i--){
                if(keys[i]=="/"){Text("/",right-9,cy-12,12,18,"TextDetailBrush");right-=14;continue;}
                Key(keys[i],right-15,cy);right-=keys[i].Length==1?34:36;
            }
            right-=36;
        }
    }
    void Key(string key,double cx,double cy,bool glyph=false)
    {
        var small=key.Length>1;
        var shape=Put(new Border{Background=B("#F4F4F1"),CornerRadius=new CornerRadius(small?7:15)},cx-(small?16:15),cy-(small?16:15),small?32:30,small?32:30);
        shape.Child=new TextBlock{Text=key,FontSize=glyph||small?15:17,Foreground=B("#0D141C"),FontWeight=glyph?FontWeights.Normal:FontWeights.Bold,
            FontFamily=glyph?new System.Windows.Media.FontFamily("Segoe MDL2 Assets"):AnikiVisualPackCreator.Infrastructure.UiFont.Family,HorizontalAlignment=System.Windows.HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    }
    // Button with a second action when held
    void HoldHint(string glyph,double cx,double cy,string label,string hold,double max=250)
    {
        Key(glyph,cx,cy,true);
        Text(label,cx+28,cy-23,max+4,Math.Min(18,18*(max-4)/Measure(label,18)));
        var second=L("Hold")+": "+L(hold);var width=Measure(second,13);
        Text(second,cx+28,cy+3,max+4,Math.Min(13,13*(max-4)/width),"TextDetailBrush");
    }
    // Theme top bar: profile, page tabs, status icons and clock
    void Header(string active,bool settings=false,string count="3",bool inVoice=false)
    {
        Box(0,0,1920,80,"TopBar",radius:0);Box(0,0,1920,80,"GlassMainBrush",radius:0,opacity:.7);Box(0,78,1920,2,"SeparatorTopBarBrush",radius:0);
        if(settings)Text("Settings",30,19,480,27,bold:true);
        else{Avatar(30,10,56);Dot(75,54,"StatusOnlineBrush");Text("Player",97,12,320,25,bold:true);Text("Online",97,44,300,15);}
        for(int i=0;i<MainTabs.Length;i++){
            var name=MainTabs[i];Text(name,MainTabXs[i],26,210,21,name==active?"TextHighlightBrush":"TextBrush",true);
            if(name!="Social")continue;
            var x=MainTabXs[i]+Measure("Social",21,true)+10;
            Box(x,27,26,26,"AnikiPillBackgroundBrush","AnikiPillTextBrush",1.5,13);Text(count,x,30,26,14,"AnikiPillTextBrush",true).TextAlignment=TextAlignment.Center;
            if(inVoice)Icon("\uE7F6",x+30,29,25,19,"StatusOnlineBrush");
        }
        // The Settings page keeps only the screen, battery and clock
        if(!settings){
            Icon("\uEA8F",1500,27,42,26);Box(1517,20,20,20,"AnikiPillBackgroundBrush","AnikiPillTextBrush",1.5,10);Text("3",1517,21,20,12,"AnikiPillTextBrush",true).TextAlignment=TextAlignment.Center;
            Text("🏆",1571,24,40,22);Icon("\uE767",1619,27,42,26);if(!inVoice)Icon("\uE7F6",1681,27,42,26);
        }
        Icon("\uE7F4",1729,27,42,26);
        Box(1780,29,37,18,border:"TextBrush",thickness:1.5,radius:8);Box(1818,34,2,8,"TextBrush",radius:1);Text("100",1780,30,37,11,bold:true).TextAlignment=TextAlignment.Center;
        Text("14:02",1834,25,80,20);
    }
    void Footer(string hints="LB / RB Switch section       Ⓑ Back",bool dots=true)
    {
        Box(0,1008,1920,72,"BottomBar",radius:0,opacity:.18);Box(0,1008,1920,72,"GlassMainBrush",radius:0);
        Box(0,1008,1920,1,"GlassInnerLineBrush",radius:0,opacity:.6);
        Text(hints,1160,1030,730,19);
        if(dots)for(int i=0;i<5;i++){
            var dot=Put(new Ellipse(),922+i*22,1039,9,9);Resource(dot,Shape.FillProperty,i==0?"PageDotsFocusBrush":"PageDotsBackgroundBrush");}
    }
    void Section(string title,double x,double y,double w=900)
    {Box(x,y+6,4,27,"TextHighlightBrush",radius:2);Text(title,x+21,y,w,27,bold:true);}
    void Progress(double x,double y,double w,double percent=.4)
    {Box(x,y,w,8,"ProgressBackgroundBrush",radius:0);Box(x,y,w*percent,8,"ProgressBrush",radius:0);}
    void Focus(double x,double y,double w,double h,double radius=18)
    {Box(x-3,y-3,w+6,h+6,border:"FocusGameBorderBrush",thickness:3,radius:radius+2);Sheen(x-3,y-3,w+6,h+6,3,radius+2);}
    // Moving outline and light of the selected card, shown still and only while their setting is selected
    void Sheen(double x,double y,double w,double h,double thickness,double radius)
    {
        Box(x,y,w,h,border:"AnimatedFocusGameBorderBrush",thickness:thickness,radius:radius).Tag="Context:AnimatedFocusGameBorderBrush";
        // Light crossing the card, stopped halfway
        Shade(x,y,w,h,Linear("0,0","1,1",("#00000000",0),("CoverFlash_VerySoft",.38),("CoverFlash_Soft",.44),("CoverFlash_Core",.50),("CoverFlash_Tail",.56),("#00000000",.76)),
            "CoverFlash_Core",radius).Tag="Context:CoverFlash_Core";
    }
    void Action(string title,double x,double y,double w,bool selected=false,string? fill=null)
    {Box(x,y,w,64,fill??(selected?"AnikiSettingsFlatRowFocus":"AnikiSettingsFlatRowBackground"),selected?"FocusGameBorderBrush":"AnikiSettingsFlatRowLine",2,13);Text(title,x+(w<100?10:22),y+17,w-(w<100?20:40),w<100?14:23,bold:true);}
    void GameCard(string title,double x,double y,double w,double h,int variant=0,bool selected=false,bool caption=true,string border="HubCardBorderBrush")
    {
        Art(x,y,w,h,variant);if(caption){Box(x,y+h-76,w,76,"AnikiCardBannerBrush",radius:0);Text(title,x+18,y+h-64,w-34,23,bold:true);Text("9h 06 · 101h 17 total",x+18,y+h-32,w-34,16,"TextAltBrush");}
        Box(x,y,w,h,border:selected?"FocusGameBorderBrush":border,thickness:selected?3:2,radius:20);if(selected)Sheen(x,y,w,h,3,20);
    }
    void Library()
    {
        Box(0,0,1920,1080,"BackgroundItem",radius:0);Header("Library");Text("Library",60,102,600,29,bold:true);Text("434 games",1720,106,190,20,"TextHighlightBrush",true);
        var tabs=new[]{"All games","Installed","Not installed","Favorites","Steam","Epic"};
        for(int i=0;i<tabs.Length;i++)Text(tabs[i],60+i*160,158,155,23,i==0?"TextHighlightBrush":"TextAltBrush");
        // Outline at rest, filled only on focus
        void Oval(string label,double x,double w)
        {
            Box(x,152,w,46,null,"AnikiSettingsFlatRowLine",2,19);
            Fit(label,18,x+w/2,174,w-28,"TextBrush");
        }
        Oval("Search",1230,300);Oval("Sort: Name",1545,150);Oval("Filter: All",1710,150);
        for(int row=0;row<3;row++)for(int col=0;col<7;col++){
            var x=72+col*253;var y=218+row*259;Art(x,y,234,234,col+row*7);
            Box(x,y,234,234,border:row==0&&col==1?"FocusGameBorderBrush":"AnikiSettingsFlatRowLine",thickness:row==0&&col==1?4:1,radius:12);if(row==0&&col==1)Sheen(x,y,234,234,4,12);
        }
        Footer("LT / RT Filter       Ⓐ Select       Ⓨ Search       Ⓑ Back",false);Text(games[1],60,1025,800,22,bold:true);

    }
    void Home()
    {
        Box(0,0,1920,1080,"SecondaryViewBackground",radius:0);Art(0,0,1920,1080,opacity:.12,radius:0,wallpaper:true);Header("Home");
        HomeProfileCard();
        HomeArtCard(70,529,501,422,3,"Continue","Yakuza 0","0m  ·  "+L("Yesterday"),34);
        HomeArtCard(601,529,616,202,5,"Friends",string.Format(L("{0} is playing {1}"),L("Player")+" 2",games[5]),L("Right now"),20,0);
        HomeArtCard(601,749,616,202,6,"Captures",games[6],null,20,3);
        // Card label: shown only while its colour is edited.
        const string label="Context:HubSuggestedGameBannerBackgroundBrush";
        var tag=Measure("News",14)+28;
        Box(617,545,tag,31,"HubSuggestedGameBannerBackgroundBrush",radius:12).Tag=label;
        Text("News",631,551,tag,14,"TextHubSuggestedGameBannerBrush").Tag=label;
        HomeInfoCard(529,"Batteries");
        Icon("\uE7FC",1250,594,30,20,"TextBrush");Text("No controller connected",1284,593,540,17,opacity:.85);
        HomeInfoCard(676,"Latest notification");
        Icon("\uE7BF",1256,739,54,24);Box(1295,721,20,20,"AnikiPillBackgroundBrush","AnikiPillTextBrush",1,10);
        Text("3",1295,722,20,12,"AnikiPillTextBrush",true).TextAlignment=TextAlignment.Center;
        Text("Wishlist deal",1324,722,510,19,bold:true);Text(string.Format(L("{0} from your wishlist is now {1} off."),"Yakuza Kiwami","-70%"),1324,747,510,15,opacity:.85);
        Text("21/12/2026 10:11",1324,769,300,12,opacity:.65);
        HomeInfoCard(822,"Storage");
        string[] drives={"C:   90 GB","D:   12 GB","E:   232 GB","F:   88 GB","G:   910 GB"};
        string[] rings={"#D9534F","#D9534F","#3FB950","#F0941F","#3FB950"};
        for(int i=0;i<drives.Length;i++){
            var x=1272+i%4*144;var y=879+i/4*38;
            Put(new Ellipse{Stroke=B(rings[i]),StrokeThickness=2.5},x-14.5,y-14.5,29,29);Box(x-7,y-4,14,8,border:"TextBrush",thickness:1.5,radius:3);
            Text(drives[i],x+24,y-11,115,15,bold:true);
        }
        HoldHint("\uE7C4",58,1050,"Notification Center","Quick Launch");
        HoldHint("\uE700",58+28+Math.Max(Measure("Notification Center",18),170)+40,1050,"Menu","Power");
        for(int i=0;i<8;i++){var dot=Put(new Ellipse(),879+i*22,1031,8,8);Resource(dot,Shape.FillProperty,i==0?"PageDotsFocusBrush":"PageDotsBackgroundBrush");}
        ButtonHints(1880,1050,("Select",new[]{"A"}),("Switch section",new[]{"LT","/","RT"}),("Edit Home",new[]{"X"}));
    }
    void HomeProfileCard()
    {
        const double x=392,y=146,w=1136,h=308;
        Box(x,y,w,h,"ArtworkCardBaseBrush",radius:20);Art(x,y,w,h,radius:20,wallpaper:true);
        // Card colour from the middle to the right edge, under the statistics
        var shade=Box(x,y,w,h,"ArtworkCardBaseBrush",radius:20);
        shade.OpacityMask=new LinearGradientBrush(new GradientStopCollection{new(Colors.Transparent,.40),new(Color.FromArgb(0x42,255,255,255),.60),new(Color.FromArgb(0xC9,255,255,255),.80),new(Colors.White,.93)},0);
        Shade(x,y,w,h,Linear("0,0","1,0",("#96000000",0),("#52000000",.30),("#18000000",.52),("#00000000",1)),"",20);
        Shade(x,y,w,h,Linear("0,0","0,1",("#00000000",.24),("#30000000",.58),("#B8000000",1)),"",20);
        Focus(x,y,w,h);
        Text("🏆",438,176,80,48,"OnArtworkHighlightBrush");
        Text("Player",434,253,500,28,"PreviewPlayerTitleBrush",true);Text("RPG fan",434,289,300,18,"PreviewPlayerTextBrush");
        var chip=Measure("Level 101",14,true)+30;
        Box(434,321,chip,30,border:"OnArtworkBrush",thickness:1.2,radius:15);Text("Level 101",449,326,chip,14,"OnArtworkBrush",true);
        var chipX=434+chip+9;var play=Math.Min(330,Measure("Total play time: 465d 7h",14,true)+30);
        Box(chipX,321,play,30,border:"OnArtworkBrush",thickness:1.2,radius:15);Text("Total play time: 465d 7h",chipX+15,326,play-20,14,"OnArtworkBrush",true);
        void Glass(double gx,double gy,double gw,double gh){var glass=Box(gx,gy,gw,gh,border:"AnikiSettingsFlatRowLine",thickness:1.2,radius:11);glass.Background=B("#46000000");}
        Glass(424,366,579,66);
        string[] tl={"Top platform","Top franchise","Top tag"};string[] tv={"Steam","Call of Duty","Action"};double[] tx={494,675,878};
        for(int i=0;i<3;i++){Text(tl[i],tx[i],381,i==2?122:128,12,"PreviewPlayerTextBrush");Text(tv[i],tx[i],398,i==2?122:128,14,"PreviewPlayerTextBrush",true);}
        foreach(var line in new[]{620d,806})Box(line,379,1,40,"AnikiSettingsFlatRowLine",radius:0);
        string[] sl={"Total Games","Installed","Favorite","Monthly play time","Played this month","Completed Games"};
        string[] sv={"514","30","24","1h 45m","4","47"};
        for(int i=0;i<6;i++){var sx=1107+i%2*197;var sy=192+i/2*74.5;Glass(sx,sy,187,66);Text(sl[i],sx+11,sy+10,170,12,"PreviewPlayerTextBrush");Text(sv[i],sx+11,sy+28,170,21,"PreviewPlayerTitleBrush",true);}
    }
    void HomeArtCard(double x,double y,double w,double h,int art,string label,string title,string? detail,double size,int dot=-1)
    {
        Box(x,y,w,h,"AnikiCardBaseBrush",radius:20);Art(x,y,w,h,art,radius:20);
        Shade(x,y,w,h,Linear("0,0","0,1",("#00000000",.3),("#B0000000",.62),("#F5000000",1)),"",20);
        Box(x,y,w,h,border:"HubCardBorderBrush",thickness:2,radius:20);
        var tx=x+(size>30?26:19);var bottom=y+h-(size>30?47:15);
        if(detail!=null){bottom-=20;White(detail,tx,bottom,w-60,size>30?17:14,opacity:.85);}
        var ty=bottom-size*1.35-(size>30?6:0);White(title,tx,ty,w-(dot<0?50:130),size,true);
        Text(label,tx,ty-23,w-60,15,"HubCardLabelBrush",true);
        if(dot>=0){var dx=x+w-94;for(int i=0;i<5;i++){var dw=i==dot?20:8;Box(dx,y+h-24,dw,4,i==dot?"PageDotsFocusBrush":"PageDotsBackgroundBrush",radius:2);dx+=dw+4;}}
    }
    void HomeInfoCard(double y,string title)
    {
        Box(1235,y,616,129,"AnikiCardBannerBrush","HubCardBorderBrush",2,20);Text(title,1256,y+12,560,15,"TextHighlightBrush",true);
    }
    void Profile()
    {
        // Header with level and trophies, section list, then the overview cards
        Box(0,0,1920,1080,"SecondaryViewBackground",radius:0);Art(0,0,1920,1080,opacity:.13,radius:0,wallpaper:true);
        Avatar(65,85,116,"TextHighlightBrush");Text("Player",213,90,700,46,bold:true);
        var badge=Measure("RPG fan",16)+28;var second=Measure("Afternoon player",16)+28;
        Box(213,162,badge,34,"AnikiPillBackgroundBrush","AnikiSettingsFlatRowLine",1,9);Text("RPG fan",227,169,badge,16,"AnikiPillTextBrush");
        Box(222+badge,162,second,34,"AnikiPillBackgroundBrush","AnikiSettingsFlatRowLine",1,9);Text("Afternoon player",236+badge,169,second,16,"AnikiPillTextBrush");
        Text("Level",1113,160,120,15,"TextDetailBrush");Text("★",1113,190,40,27,"TextHighlightBrush");Text("101",1160,188,90,32,bold:true);
        Text("Next level",1238,180,130,13,"TextDetailBrush");Text("19%",1382,180,60,13);
        Box(1238,204,170,4,"AnikiSettingsFlatRowLine",radius:2);Box(1238,204,32,4,"TextHighlightBrush",radius:2);
        Box(1435,162,1.5,60,"AnikiSettingsFlatRowLine",radius:0);
        var cups=new[]{"#D8DDE3","#C9AF78","#AEB4BA","#C08A4E"};var counts=new[]{"47","1293","1625","1156"};
        for(int i=0;i<4;i++){var x=1465+i*103;Put(new Border{Background=B(cups[i]),CornerRadius=new CornerRadius(5)},x,182,22,18);Put(new Border{Background=B(cups[i])},x+7,200,8,7);Text(counts[i],x+34,178,80,22,bold:true);}
        Box(60,242,1800,1,"AnikiSettingsFlatRowLine",radius:0);

        void Nav(string glyph,string label,double y,bool active=false)
        {
            if(active)Box(60,y-28,380,56,"AnikiSettingsFlatRowFocus","TextBrush",2,8);
            var brush=active?"TextHighlightBrush":"TextDetailBrush";Icon(glyph,72,y-12,36,24,brush);Text(label,130,y-16,290,22,brush);
        }
        void Group(string label,double y)=>Text(label,78,y,300,14,"TextDetailBrush",true);
        Nav("\uE77B","Profile",285,true);Box(76,326,350,1.5,"AnikiSettingsFlatRowLine",radius:0);
        Group("Gaming",345);Nav("\uE9D2","Activity",397);Nav("\uE823","Playtime",457);Nav("\uE787","Your year",517);
        Group("Achievements",569);Nav("\uE734","Achievements",621);Nav("\uE9D9","Progress",681);
        Group("Library",733);Nav("\uE8F1","Collection",785);Nav("\uE768","To play",845);Nav("\uEDA2","Storage",905);

        // Last played, selected
        Box(502,263,546,286,"AnikiCardBaseBrush",radius:20);Art(502,263,546,286,3,opacity:.45,radius:20);
        Shade(502,263,546,286,Linear("0,0","1,0",("OverlayMenu_Mid",0),("#00000000",1)),"AnikiCardBaseBrush",20);
        Focus(502,263,546,286);Art(527,407,120,120,3,radius:10);
        Text("Last played",667,438,340,16,"TextHighlightBrush",true);Text("Yakuza 0",667,464,360,28,bold:true);Text("2d ago  ·  5h 21m",667,506,340,17,"TextDetailBrush").Text=L("2d ago  ·  5h 21m");

        Box(502,563,546,97,"AnikiSettingsFlatRowBackground","MenuBorderBrush",1.5);Art(520,578,70,66,5,radius:8);
        Text("LATEST ACHIEVEMENT",633,587,400,14,"TextDetailBrush").Text=L("LATEST ACHIEVEMENT")+"  ·  The Witcher 3";Text("A new beginning",633,612,290,24);Text("25/10/2026",936,604,100,17,"TextDetailBrush");

        void Glass(double x,double y,double w,double h,double radius=18){Box(x,y,w,h,"AnikiCardBaseBrush",radius:radius,opacity:.85);Box(x,y,w,h,"GlassMainBrush","MenuBorderBrush",1.5,radius);}
        Glass(502,676,546,276);
        Text("Collection",529,770,200,13,"TextDetailBrush");Text("509",529,792,200,38,bold:true);Text("Total Games",529,842,200,14,"TextDetailBrush");
        Art(900,748,108,108,6,radius:8);Art(825,760,108,108,0,radius:8);Art(750,772,108,108,3,radius:8);

        Glass(1063,263,784,435,22);Section("Top 3 of the year",1093,284,470);Text("by playtime",1560,297,258,15,"TextDetailBrush").TextAlignment=TextAlignment.Right;
        void Podium(double x,double y,double size,int game,string rank,string name,string time,bool first=false)
        {
            Art(x,y,size,size,game,radius:10);if(first)Box(x,y,size,size,border:"TextHighlightBrush",thickness:3,radius:10);
            Box(x+10,y+10,38,26,first?"ActiveButtonBackgroundBrush":"AnikiSettingsFlatRowBackground",radius:7);Text(rank,x+10,y+13,38,15,first?"ActiveButtonForegroundBrush":"TextBrush",true).TextAlignment=TextAlignment.Center;
            Fit(name,18,x+size/2,y+size+22,size+60,first?"TextHighlightBrush":"TextBrush");Fit(time,15,x+size/2,y+size+45,size,"TextDetailBrush",false);
        }
        Podium(1125,422,194,5,"#2","The Witcher 3","52h 53m");Podium(1341,362,234,3,"#1","Yakuza 0","59h 38m",true);Podium(1608,452,165,8,"#3","Sifu","33h 25m");

        void Figure(string glyph,double x,double y,string label,string value)
        {
            Box(x,y,384,111,"AnikiSettingsFlatRowBackground","MenuBorderBrush",1.5);Icon(glyph,x+18,y+34,48,34,"TextHighlightBrush");
            Text(label,x+78,y+30,295,15,"TextDetailBrush");var size=Math.Min(26,26*285/Measure(value,26,true));Text(value,x+78,y+52,302,size,bold:true).Text=L(value);
        }
        Figure("\uE77B",1063,714,"Player profile","Afternoon player");Figure("\uE823",1463,714,"Your time slot","Sunday, 12 PM – 3 PM");
        Figure("\uE787",1063,841,"Active days","9");Figure("\uE916",1463,841,"Played this year","308h 30m");
        Box(0,1008,1920,72,"BottomBar",radius:0,opacity:.18);Box(0,1008,1920,72,"GlassMainBrush",radius:0);Box(0,1008,1920,1,"SeparatorBottomBarBrush",radius:0);
        ButtonHints(1865,1044,("Back",new[]{"B"}),("Select",new[]{"A"}),("Switch section",new[]{"LB","/","RB"}));
    }
    void Settings()
    {
        Box(0,0,1920,1080,"SecondaryViewBackground",radius:0);Art(0,0,1920,1080,opacity:.10,radius:0,wallpaper:true);Header("Settings",settings:true);
        // Sections spread evenly whatever the length of their translation
        string[] sections={"General","Startup","Appearance","Games","In-game","Audio and video","Controls","Steam","Notifications","System"};
        double size=20,used=sections.Sum(section=>Measure(section,20,true));
        if(used>1190){size*=1190/used;used=1190;}
        var gap=Math.Min(40,(1470-used)/(sections.Length-1));var left=960-(used+gap*(sections.Length-1))/2;
        Key("LT",left-43,108);
        for(int i=0;i<sections.Length;i++){var width=Measure(sections[i],size,true);Text(sections[i],left,108-size*.67,width+6,size,i==0?"TextHighlightBrush":"TextDetailBrush",true);left+=width+gap;}
        Key("RT",left-gap+43,108);
        Text("General",70,167,1000,33,bold:true);Text("Profile",1450,181,400,19,"TextDetailBrush").TextAlignment=TextAlignment.Right;
        Box(70,231,1780,1,"AnikiSettingsFlatRowLine",radius:0);Box(1059,244,1.5,752,"TextBrush",radius:0);
        Section("Profile",90,262);SettingRow("User name","Player",314,true);SettingRow("Use Steam profile picture","●",390);
        SettingRow("Choose an avatar",L("Avatar Default")+"  ⌄",466);SettingRow("Include hidden games","●",542);
        Section("Screen saver",90,632);SettingRow("Enable Aniki screensaver","●",684);SettingRow("Screensaver idle delay","30 min  ⌄",760);
        SettingRow("Games shown in screensaver",L("Installed Games")+"  ⌄",836);SettingRow("Time per game","15 sec  ⌄",912);
        Text("User name",1098,266,740,29,bold:true);var help=Text("Sets the name displayed in the Aniki ReMake theme. It does not change your Steam account name.",1098,320,735,21,"TextDetailBrush");help.TextWrapping=TextWrapping.Wrap;help.Height=150;
        ButtonHints(1865,1044,("Back",new[]{"B"}),("Select",new[]{"A"}),("Switch section",new[]{"LT","/","RT"}),("Contents / search",new[]{"Y"}));
    }
    void SettingRow(string title,string value,double y,bool focus=false)
    {Box(71,y,949,69,focus?"AnikiSettingsFlatRowFocus":"AnikiSettingsFlatRowBackground",focus?"FocusGameBorderBrush":"AnikiSettingsFlatRowLine",2,11);Text(title,92,y+20,value is "●" or "○"?820:620,21);if(value is "●" or "○")
        {
            Box(952,y+23,46,24,"AnikiSettingsChoiceBackground","TextBrush",2,12);
            var thumb=Put(new Ellipse(),952+(value=="●"?24:4),y+27,16,16);Resource(thumb,Shape.FillProperty,"TextHighlightBrush");
        }
        else Text(value,718,y+21,280,20).TextAlignment=TextAlignment.Right;}
    void Store()
    {
        Backdrop(.2);Header("Store");
        var cats=new[]{"Featured","For You","Events","Deals","Upcoming","Browse"};
        for(int i=0;i<cats.Length;i++)Text(cats[i],637+i*123,96,148,20,i==4?"TextHighlightBrush":"TextAltBrush",true);
        Section("Upcoming",109,184);Box(1534,178,276,64,null,"AnikiSettingsFlatRowLine",2,13);Text("⚲  Release Date    ›",1556,195,236,23,"TextBrush",true);
        // The games are illustrative; row geometry and palette match the Upcoming view.
        for(int i=0;i<4;i++){
            double x=235,y=265+i*198,w=1452,h=156;
            Box(x,y,w,h,"BackgroundMenu",radius:20);
            Art(x+3,y+3,363,h-6,i+4,radius:0).CornerRadius=new CornerRadius(17,0,0,17);
            Text(games[i+4],x+391,y+20,w-425,27,bold:true);
            Text("Discover a new adventure and explore its world.",x+391,y+65,w-425,19,"TextAltBrush");
            Text("▦  2027-01-"+(7+i*3).ToString("00"),x+391,y+113,700,20,"TextAltBrush");
            Box(x,y,w,h,border:i==0?"FocusGameBorderBrush":"HubCardBorderBrush",thickness:i==0?3:2,radius:20);if(i==0)Sheen(x,y,w,h,3,20);
        }
        Footer("LT / RT Switch section       Ⓐ Select");
    }
    // Community packs: tags use the pill colours, filter and sort buttons the panel gradient
    void CommunityPacks()
    {
        Backdrop(.2);Header("Store");Section("Community packs",109,112);
        double fx=109;var filters=new[]{"All","New","Updates","Installed"};
        for(int i=0;i<filters.Length;i++){
            var w=Measure(filters[i],17,true)+44;
            Box(fx,172,w,38,null,i==0?"TextHighlightBrush":"AnikiSettingsFlatRowLine",i==0?2:1.5,19);
            Fit(filters[i],17,fx+w/2,190,w-20,"TextBrush");fx+=w+12;
        }
        var sort=Measure("Newest",17,true)+68;Box(1810-sort,172,sort,38,null,"AnikiSettingsFlatRowLine",1.5,19);
        Text("Newest",1832-sort,179,sort-50,17,"TextBrush",true);Text("▾",1782,179,20,17,"TextBrush",true);
        var names=new[]{"Neon Night","Forest","Retro Wave","Minimal","Ocean","Sunset"};
        var downloads=new[]{"1.2K","864","640","512","298","120"};var likes=new[]{"96","71","48","35","22","9"};
        for(int i=0;i<6;i++){
            double x=109+i%3*576,y=244+i/3*374,w=549,h=342;
            Art(x,y,w,h,i+3,radius:18);Shade(x,y+h-150,w,150,Linear("0,0","0,1",("#00000000",0),("#D9000000",1)),"",18);
            White(names[i],x+20,y+h-74,w-250,23,true);White("Player",x+20,y+h-40,w-250,15,opacity:.8);
            var right=x+w-12;
            foreach(var value in new[]{"♥ "+likes[i],"⬇ "+downloads[i]}){
                var tag=Measure(value,18,true)+28;Box(right-tag,y+h-46,tag,34,"AnikiPillBackgroundBrush","AnikiPillTextBrush",1.5,14);
                Fit(value,18,right-tag/2,y+h-30,tag-8,"AnikiPillTextBrush");right-=tag+6;
            }
            if(i==1||i==3){
                var label=i==1?"NEW":"Installed";var tag=Measure(label,18,true)+28;
                Box(x+w-12-tag,y+12,tag,34,"AnikiPillBackgroundBrush","AnikiPillTextBrush",1.5,14);Fit(label,18,x+w-12-tag/2,y+28,tag-8,"AnikiPillTextBrush");
            }
            if(i==0)Focus(x,y,w,h);
        }
        Footer("Ⓐ Select       Ⓑ Back",false);
    }
    void FriendProfile()
    {
        Backdrop(.2);Box(100,41,439,944,"BackgroundMenu","AnikiSettingsFlatRowLine",2,18);Avatar(132,73,124,"AnikiSettingsFlatRowLine");
        Text("Steam friend",130,217,380,34,bold:true);Text("Online",130,266,380,22,"StatusOnlineBrush");
        Text("Yakuza 0",130,297,380,18,"TextDetailBrush");Action("Messages",130,340,380,true);Action("Achievements",130,404,380);Action("View on Steam",130,468,380);
        var labels=new[]{"Steam level","Badges","Last 2 weeks","Last online","Games","In common","Total playtime","Achievement level","Score"};var vals=new[]{"6","4","24h 07","11/11/2026","84","50","2758h 28","8","1935"};
        for(int i=0;i<labels.Length;i++){var y=565+i*35+(i>=4?22:0)+(i>=7?20:0);Text(labels[i],130,y,250,16,"TextAltBrush");Text(vals[i],410,y-3,104,20,bold:true);}
        Text("Overview",569,52,170,21,"TextHighlightBrush");Text("Collection",750,52,170,21,"TextAltBrush");Text("Achievements",940,52,300,21,"TextAltBrush");Text("Played in the last 2 weeks",570,102,1200,23,bold:true);
        for(int row=0;row<2;row++){var y=row==0?148:456;if(row==1)Text("Most played",570,414,1200,23,bold:true);for(int col=0;col<3;col++){GameCard(games[col+row*3],563+col*420,y,399,249,col+row*3,border:"AnikiSettingsFlatRowLine");if(row==0||col==1){var owned=Measure("In your library",14,true)+24;Box(577+col*420,y+14,owned,30,"AnikiPillBackgroundBrush","AnikiPillTextBrush",1,9);Text("In your library",589+col*420,y+19,owned,14,"AnikiPillTextBrush",true);}}}
        Text("Recent achievements",570,731,1200,23,bold:true);for(int i=0;i<2;i++){var y=769+i*114;Box(569,y,1236,100,"AnikiSettingsFlatRowBackground","AnikiSettingsFlatRowLine",2,16);Art(586,y+18,62,63,1);Text("A new beginning",664,y+13,1100,22,bold:true);Text("Yakuza 0 · 05/11/2026",664,y+43,1100,16,"TextAltBrush");Text("A recently unlocked achievement",664,y+69,1100,16,"TextDetailBrush");}
        Text("LB / RB Switch section       Ⓐ Select       Ⓧ Messages       Ⓑ Back",1160,1025,740,19);
    }
    TextBlock Icon(string glyph,double x,double y,double w,double size=22,string brush="TextBrush")
    {
        var icon=Text(glyph,x,y,w,size,brush);
        icon.FontFamily=new System.Windows.Media.FontFamily("Segoe MDL2 Assets");
        icon.TextAlignment=TextAlignment.Center;
        return icon;
    }
    void Dot(double x,double y,string brush)
    {
        var dot=Put(new Ellipse{StrokeThickness=1},x,y,13,13);
        Resource(dot,Shape.FillProperty,brush);
        Resource(dot,Shape.StrokeProperty,"AnikiSettingsFlatRowLine");
    }
    void RoundAction(string glyph,double x,double y)
    {
        var circle=Put(new Ellipse{StrokeThickness=2},x,y,46,46);
        Resource(circle,Shape.FillProperty,"AnikiSettingsFlatRowBackground");
        Resource(circle,Shape.StrokeProperty,"AnikiSettingsFlatRowLine");
        Icon(glyph,x,y+12,46,20);
    }
    void SocialHeader(string count, bool inVoice=false)
    {
        // En-tête Social partagé.
        Box(0,0,1920,1080,"SecondaryViewBackground",radius:0);
        Header("Social",count:count,inVoice:inVoice);

        Text("Social",140,125,155,44).FontWeight=FontWeights.Light;
        Icon("\uE716",281,147,24,22,"TextDetailBrush");
        Text(count,311,143,50,24,"TextDetailBrush");
        Avatar(1590,124,52);Dot(1628,163,"StatusOnlineBrush");
        Text("Player 1",1658,127,200,23,bold:true);Text("Online",1658,158,200,16,"TextDetailBrush");
        Box(140,195,1640,2,"AnikiSettingsFlatRowLine",radius:0);

    }
    void SocialFooter(string hints="Ⓨ Status     Ⓐ Select     Ⓑ Back")
    {
        Box(0,1008,1920,72,"BottomBar",radius:0,opacity:.18);
        Box(0,1008,1920,72,"GlassMainBrush",radius:0);
        Box(0,1008,1920,1,"SeparatorBottomBarBrush",radius:0);
        Text(hints,1390,1032,425,19).TextAlignment=TextAlignment.Right;
    }
    void SocialRail(string active, bool inVoice=false, string onlineCount="4")
    {
        var labels=new[]{"Online","All","Steam","Discord","Messages","Voice","Servers","Requests","Add Friend","Notifications","Refresh"};
        var icons=new[]{"","\uE716","","","\uE8BD","\uE7F6","\uE902","\uE8FA","\uE710","\uEA8F","\uE72C"};
        var ys=new[]{242d,309,376,443,533,600,667,755,822,889,956};
        for(int i=0;i<labels.Length;i++)
        {
            var y=ys[i];var brush=labels[i]==active?"TextBrush":"TextDetailBrush";
            if(i==0)Dot(162,y+15,"StatusOnlineBrush");
            else if(i==2||i==3)
            {
                Put(new Ellipse{Fill=B(i==2?"#687583":"#5865F2")},157,y+8,26,26);
                Text(i==2?"S":"D",157,y+10,26,15,"TextBrush",true).TextAlignment=TextAlignment.Center;
            }
            else Icon(icons[i],150,y+8,40,24,brush);
            Text(labels[i],208,y+7,280,22,brush);
            if(i==0||i==4)Text(i==0?onlineCount:"2",492,y+9,28,18,"TextDetailBrush").TextAlignment=TextAlignment.Right;
            if(i==5&&inVoice)Dot(505,y+15,"StatusOnlineBrush");
            if(i==9){Box(501,y+13,18,18,"BadgeBackgroundBrush",radius:9);Text("2",501,y+13,18,12,"TextBrush",true).TextAlignment=TextAlignment.Center;}
        }
        Box(140,506,400,2,"AnikiSettingsFlatRowLine",radius:0);
        Box(140,729,400,2,"AnikiSettingsFlatRowLine",radius:0);
    }
    void Social()
    {
        SocialHeader("3");SocialRail("All",onlineCount:"3");
        void Friend(double y,string name,string status,string platform,bool selected=false,bool offline=false,bool unread=false)
        {
            if(!offline)Dot(597,y+39,status=="Yakuza 0"?"StatusInGameBrush":"StatusOnlineBrush");
            Box(632,y,1140,92,selected?"AnikiSettingsFlatRowFocus":"AnikiSettingsFlatRowBackground",selected?"TextBrush":"AnikiSettingsFlatRowLine",selected?3:2,6,offline?.5:1);
            Avatar(643,y+10,72);Text(name,742,y+17,760,24,offline?"TextDetailBrush":"TextBrush");
            Text(status,742,y+50,760,18,"TextDetailBrush");
            if(unread)Dot(1655,y+39,"BadgeBackgroundBrush");
            Text(platform,1680,y+33,78,18,"TextDetailBrush");
        }
        Text("IN GAME · 1",632,244,400,15,"TextDetailBrush",true).Text=L("IN GAME · 1");
        Friend(273,"Player 2","Yakuza 0","Steam",true);
        Text("ONLINE · 2",632,380,400,15,"TextDetailBrush",true).Text=L("ONLINE · 2");
        Friend(409,"Player 3","Online","Discord",unread:true);Friend(511,"Player 4","Online","Steam");
        Text("OFFLINE · 2",632,620,400,15,"TextDetailBrush",true).Text=L("OFFLINE · 2");
        Friend(649,"Player 5","Offline","Steam",offline:true);Friend(751,"Player 6","Offline","Discord",offline:true);
        SocialFooter();
    }
    void Voice(bool servers)
    {
        SocialHeader("4",true);SocialRail(servers?"Servers":"Voice",true);
        if(servers)
        {
            RoundAction("\uE72B",596,255);Avatar(654,255,42);Text("Aniki Community",704,264,750,23,bold:true);
            void Category(string name,double y)
            {
                Box(596,y,1176,44,"AnikiSettingsFlatRowFocus","AnikiSettingsFlatRowLine",1,13);
                Text(name,612,y+10,1060,17);Icon("\uE70D",1727,y+13,42,15,"TextDetailBrush");
            }
            Category("VOICE CHANNELS",327);
            var channels=new[]{"General","Gaming","Alternate","AFK"};
            var ys=new[]{383d,488,550,612};
            for(int i=0;i<channels.Length;i++)
            {
                var y=ys[i];Box(596,y,1176,i==0?98:54,"AnikiSettingsFlatRowBackground","AnikiSettingsFlatRowLine",1,15);
                Icon("\uE767",604,y+15,37,18,"TextDetailBrush");Text(channels[i],641,y+15,800,19,bold:true);
                Box(1645,y+7,112,40,"AnikiSettingsFlatRowFocus",i==0?"TextBrush":"AnikiSettingsFlatRowLine",1,13);
                Text("Join",1645,y+15,112,16).TextAlignment=TextAlignment.Center;
                if(i==0)Avatar(614,y+60,29);
            }
            Category("TEXT CHANNELS",685);
            for(int i=0;i<3;i++){Text("#",624,756+i*62,30,20,"TextDetailBrush");Text(new[]{"general","gaming","off-topic"}[i],651,756+i*62,1000,20);}
            Box(596,948,1176,60,"AnikiSettingsFlatRowBackground","AnikiSettingsFlatRowLine",1,12);
            Icon("\uE7F6",607,968,30,19,"StatusOnlineBrush");Text(L("General")+" / Aniki Community",641,966,1040,20,bold:true);Avatar(1718,962,36);
        }
        else
        {
            Icon("\uE7F6",594,262,34,25,"StatusOnlineBrush");Text(L("General")+" / Aniki Community",640,260,850,30);
            Box(596,316,766,72,"AnikiSettingsFlatRowFocus","TextBrush",3,6);
            Avatar(609,325,54);Text("Player 1",688,339,590,23);Icon("\uE720",1312,340,28,20,"TextDetailBrush");
            // Réglage déplié uniquement lorsque le volume est édité.
            var context="Context:SocialVoiceVolumeBrush";
            Box(596,392,766,64,"AnikiSettingsFlatRowBackground","AnikiSettingsFlatRowLine",1,6).Tag=context;
            Text("−",611,406,38,25).Tag=context;
            Box(665,421,440,6,"AnikiSettingsFlatRowLine",radius:0).Tag=context;
            Box(665,421,286,6,"SocialVoiceVolumeBrush",radius:0).Tag=context;
            Text("+",1121,406,38,25).Tag=context;
            Box(1170,404,178,40,"AnikiSettingsFlatRowFocus","AnikiSettingsFlatRowLine",1,6).Tag=context;
            Text("Mute for me",1175,412,168,17).Tag=context;
            var actions=new[]{"Share screen","Microphone","Sound","Camera","Soundboard","Browse servers","Leave voice channel"};
            var icons=new[]{"\uE7F4","\uE720","\uE7F6","\uE714","\uE8D6","\uE902","\uE8E7"};
            for(int i=0;i<actions.Length;i++)
            {
                var y=331+i*68+(i>=5?22:0);
                Icon(icons[i],1406,y+4,42,24);Text(actions[i],1470,y+4,300,22);
            }
            Box(1398,668,375,2,"AnikiSettingsFlatRowLine",radius:0);
        }
        SocialFooter();
    }
    void Messages()
    {
        SocialHeader("2");
        void Bubble(string body,double x,double y,double width,bool own=false)
        {
            Box(x,y,width,56,own?"OutgoingMessageBackgroundBrush":"AnikiSettingsFlatRowBackground",
                radius:17,opacity:own?.55:1);
            Text(body,x+14,y+8,width-28,18);
            Text(own?"00:48  "+L("Sent"):"00:48",x+14,y+34,width-28,13,"TextDetailBrush")
                .TextAlignment=TextAlignment.Right;
        }

        RoundAction("\uE72B",596,224);
        Avatar(654,224,46);Dot(689,258,"StatusOfflineBrush");
        Text("Player 3",712,226,550,22,bold:true);Text("Offline",712,253,550,16,"TextDetailBrush");
        RoundAction("\uE73E",1734,224);

        Bubble("Shall we play together tonight?",596,310,385);
        Bubble("Great!",1654,372,118,true);
        Bubble("Yes, launching the game now!",1390,434,382,true);

        Box(596,934,1060,61,"AnikiSettingsFlatRowFocus","FocusGameBorderBrush",2,15);
        Icon("\uE765",612,956,26,18,"TextDetailBrush");
        Text("Write a message…",644,953,990,18,"TextDetailBrush");
        Text("Send",1672,955,106,18).TextAlignment=TextAlignment.Center;

        Text("Player 3 is typing…",600,904,700,16,"AccentBrush").Text=L("Player 3 is typing…");

        SocialFooter("Ⓨ Status     Ⓑ Back");
    }
    void QuickMenu()
    {
        Box(0,0,1920,1080,"SecondaryViewBackground",radius:0);Header("Home");Box(0,0,1920,1080,radius:0).Background=B("#A6000000");
        const double left=42,top=20;const double sx=520/531.0,sy=1048/986.0;
        double X(double x)=>left+x*sx;double Y(double y)=>top+y*sy;
        Box(left,top,520,1048,"BackgroundMenu","MenuBorderBrush",1,16);
        Avatar(X(24),Y(58)-27,54);Text("Player",X(92),Y(58)-15,200,22,bold:true);Icon("\uE8B1",X(325)-20,Y(58)-11,40);Icon("\uE895",X(373)-20,Y(58)-11,40);
        var online=Box(X(402),Y(58)-16,104,32,radius:16);online.Background=B("#403FB968");online.BorderBrush=B("#803FB968");online.BorderThickness=new Thickness(1.2);Dot(X(411),Y(58)-6,"StatusOnlineBrush");Fit("Online",13,X(463),Y(58),66);
        string[] tabs={"Home","Activity","Audio","Settings"};double[] tx={78.5,203,327,452};
        Box(X(18),Y(130)-22,119,44,null,"TextHighlightBrush",2,13);
        for(int i=0;i<4;i++)Fit(tabs[i],17,X(tx[i]),Y(130),110,"TextBrush");
        Box(X(22),Y(157),476,1,"AnikiSettingsFlatRowLine",radius:0);
        string[] tiles={"Lock screen","Switch profile","Power"};string[] glyphs={"\uE72E","\uE779","\uE7E8"};double[] cx={99,265,432};
        for(int i=0;i<3;i++){Icon(glyphs[i],X(cx[i])-30,Y(166)+9,60,21);Fit(tiles[i],15,X(cx[i]),Y(166)+52,146);}
        Text("Quick access",X(20),Y(244),470,20,"TextHighlightBrush",true);
        string[] rows={"Profile","Achievements","Notification Center","Explore Page","Aniki Media Center","Capture Gallery","Aniki Web Browser","Theme Shop","Extension Suite","Help and Support"};
        string[] icons={"\uE77B","🏆","\uEA8F","\uE774","\uE714","\uE8B9","\uE12B","\uE719","\uEA86","\uE897"};
        for(int i=0;i<rows.Length;i++){
            var y=Y(305+i*62+(i>2?12:0));
            if(i==1)Box(X(16),y-29,488,58,"AnikiSettingsFlatRowFocus","FocusGameBorderBrush",2,14);
            if(i==1)Text(icons[i],X(59)-15,y-16,40,21);else Icon(icons[i],X(59)-20,y-10,40);
            Text(rows[i],X(102),y-14,400,20,bold:true);
        }
        Box(X(28),Y(468),464,1,"AnikiSettingsFlatRowLine",radius:0);Box(X(22),Y(931),476,1,"AnikiSettingsFlatRowLine",radius:0);
        Text("Menu",X(22),Y(950),150,13,bold:true);ButtonHints(X(488),Y(959),("Back",new[]{"B"}));
    }
    void Menu(bool shortcuts)
    {
        Backdrop(.13);Header("Home");Box(0,0,1920,1080,radius:0).Background=B("#A6000000");
        var x=shortcuts?1220:42;var y=shortcuts?86:20;var w=shortcuts?660:520;var h=shortcuts?910:1048;
        Box(x,y,w,h,"BackgroundMenu","MenuBorderBrush",1,shortcuts?24:18);
        if(!shortcuts){Art(x,y,w,h,opacity:.15);Avatar(x+24,y+34,56);Text("Player",x+90,y+45,w-120,29,bold:true);}
        else{Text("Top bar shortcuts",x+25,y+27,w-50,30,bold:true);Text("Pin your favorite features",x+25,y+67,w-50,18,"TextAltBrush");}
        var names=shortcuts?new[]{"Downloads","Achievements","Social","Music player","Web","Screenshot gallery","Community packs"}:new[]{"Profile","Notifications","Friends","Achievements","News","Store","Extras","Switch profile","Help and Support","Power"};
        for(int i=0;i<names.Length;i++){
            var yy=y+(shortcuts?102:130)+i*(shortcuts?86:80);var ww=w-(shortcuts?122:32);
            if(shortcuts||i==0)Action(names[i],x+16,yy,ww,i==0);
            else Text(names[i],x+100,yy+18,w-125,24,bold:true);
            if (shortcuts)
            {
                var on = i < 3;
                var pin = Put(new Ellipse { StrokeThickness = 2 }, x + w - 83, yy + 5, 56, 56);
                Resource(pin, Shape.FillProperty, on ? "ActiveButtonBackgroundBrush" : "GlassWindowBrush");
                Resource(pin, Shape.StrokeProperty, "AnikiSettingsFlatRowLine");
                Text(on ? "✓" : "+", x + w - 67, yy + 14, 40, 28, on ? "ActiveButtonForegroundBrush" : "TextBrush");
            }
        }
        Text("Ⓐ Select       Ⓑ Back",x+24,y+h-52,w-48,21);
    }
    void Details()
    {
        Art(0,0,1920,1080,radius:0,wallpaper:true);Box(0,0,1920,1080,"ShadeBackgroundDetails",radius:0);Header("My games");Text("Yakuza 0",210,405,900,75,bold:true);
        Box(50,542,930,392,"BackgroundItem","MenuBorderBrush",1,22,opacity:.82);Art(67,588,300,301,3);
        Text("Ryu Ga Gotoku Studio · 2025",386,565,560,21,"TextAltBrush");
        // Focused button: inverted (accent background, dark text), as in the theme's game details
        Box(380,596,150,64,"ActiveButtonBackgroundBrush","FocusGameBorderBrush",3,13);Fit("INSTALL",23,455,628,130,"ActiveButtonForegroundBrush");
        // Other buttons: transparent with a thin outline
        var icons=new[]{"▤","★","▣","♪","∞","≡"};
        for(int i=0;i<icons.Length;i++){var x=545+i*62;Box(x,603,50,50,border:"AnikiSettingsFlatRowLine",thickness:2,radius:13);Text(icons[i],x+13,612,26,20);}
        for(int i=0;i<6;i++){var x=397+i%3*168;var y=678+i/3*78;Text(new[]{"Time Played","Last Played","Installed","Action / Adventure","In game","Friends"}[i],x,y,162,17,"TextAltBrush");Text(new[]{"9h 04m","29/08/2026","53 GB","Single Player","1 757","2"}[i],x,y+26,162,22);}
        Box(385,813,404,58,"AnikiSettingsFlatRowBackground","AnikiSettingsFlatRowLine",1,15);Text("Achievements",408,823,350,18,bold:true);Progress(438,854,289,.16);
        Box(1231,635,618,350,"BackgroundItem","HubCardBorderBrush",1,20);Art(1241,677,598,269,1);Text("TRAILER",1251,645,560,18,"TextAltBrush");
        Footer();
    }
    void MyGames()
    {
        // Default view: vignette and shades of the theme, game header, then the cover row
        Art(0,0,1920,1080,radius:0,wallpaper:true);
        Shade(0,0,1920,1080,"<RadialGradientBrush Center='.85,.45' GradientOrigin='.85,.45' RadiusX='.75' RadiusY='1.05'>"
            +Stops(("ShadeBottom_Stop4",0),("ShadeBottom_Stop4",.42),("ShadeBottom_Stop2",.58),("ShadeBottom_Stop1",.72),("ShadeBottom_Stop0",1))+"</RadialGradientBrush>","ShadeBottom");
        Shade(0,480,1920,600,Linear("0,1","0,0",("ShadeBottom_Stop1",0),("ShadeBottom_Stop2",.35),("ShadeBottom_Stop3",.6),("ShadeBottom_Stop4",.85)),"ShadeBottom");
        Shade(0,0,1920,1080,Linear("0,0","1,0",("ShadeBottom_Stop1",0),("ShadeBottom_Stop2",.3),("ShadeBottom_Stop4",.5)),"ShadeBottom");
        Header("My games");
        Text("YAKUZA 0",150,300,900,92,bold:true);
        Box(1810,322,130,47,"GlassWindowBrush","GlassInnerLineBrush",1,4);Text("18+",1851,323,69,32,bold:true);
        Text("Action  ·  2025",152,448,700,21,opacity:.8);
        var chipX=150d;
        void Chip(string icon,string text)
        {
            var w=Measure(text,18)+58;Box(chipX,491,w,37,"AnikiOverlayMid65Brush","AnikiSettingsFlatRowLine",1,10);
            if(icon=="🏆")Text(icon,chipX+12,497,30,17);else Icon(icon,chipX+8,501,30,17);
            Text(text,chipX+41,497,w,18);chipX+=w+10;
        }
        Chip("\uE823","2h 3m");Chip("\uE81C",string.Format(L("Played on {0}"),"25/10"));Chip("🏆","1 / 59");Chip("\uE8F1","Steam");
        var description=Text("Discover a new adventure, explore a rich world and meet your favorite characters.",152,544,740,19);description.TextWrapping=TextWrapping.Wrap;description.Height=90;

        // Play is selected here: accent background and dark text, as on every button of this row
        Box(151,649,208,48,"ActiveButtonBackgroundBrush","FocusGameBorderBrush",2,14);Fit("Play",22,255,673,190,"ActiveButtonForegroundBrush");
        Box(375,649,208,48,border:"AnikiSettingsFlatRowLine",thickness:2,radius:14);Fit("Details",22,479,673,190);
        string[] actions={"\uE712","\uE70B","\uE714"};
        for(int i=0;i<3;i++){Box(607+i*64,649,48,48,border:"AnikiSettingsFlatRowLine",thickness:2,radius:14);Icon(actions[i],607+i*64,663,48,21);}

        Art(144,758,255,246,3,radius:12);Focus(144,758,255,246,12);
        int[] row={5,0,9,8};for(int i=0;i<4;i++)Art(433+i*283,763,243,235,row[i],radius:12);
        HoldHint("\uE7C4",1538,1050,"Notification Center","Quick Launch",182);HoldHint("\uE700",1776,1050,"Menu","Power",112);
        TopBarFocus();Toast();
    }
    // Focus on the top bar: darkening and tint cover the content, not the bar
    void TopBarFocus()
    {
        var dark=Box(0,80,1920,1000,radius:0);Resource(dark,Border.BackgroundProperty,"TopBarDimBrush");dark.Tag="Context:CinematicOverlayTintBrush";
        Box(0,80,1920,1000,"CinematicOverlayTintBrush",radius:0,opacity:.15).Tag="Context:CinematicOverlayTintBrush";
        Box(652,58,76,3,"FocusGameBorderBrush",radius:1).Tag="Context:CinematicOverlayTintBrush";
    }
    // Play time notification, with its accent chip
    void Toast()
    {
        Box(1440,122,440,94,"NotificationBackgroundBrush","NotificationBorder",1,14);
        Box(1458,148,42,42,"AccentBrush",radius:21,opacity:.22);Icon("\uE916",1458,159,42,20,"AccentBrush");
        Text("Playtime",1514,132,350,14,"AccentBrush",true);Text("Yakuza 0",1514,151,350,19,bold:true);Text("1h 24m",1514,181,350,15,"TextDetailBrush");
    }
    void MyGamesStrip()
    {
        Art(0,0,1920,1080,radius:0,wallpaper:true);
        // ShadeBackground belongs to a conditional alternate layout; this scene uses ShadeBottom.
        Box(0,0,1920,1080,"ShadeBottom",radius:0);
        Box(0,0,1920,1080,"ShadeBackgroundDetails",radius:0);
        Header("My games");Text("Yakuza 0",150,345,1100,90,bold:true);
        Box(1810,321,110,49,"GlassWindowBrush","GlassInnerLineBrush",1,0);
        Text("16+",1833,326,80,30,"TextAltBrush",true);
        // Main.xaml paints the entire game-list panel, including behind and below the covers.
        Box(0,741,1920,339,"GameListFrameBackgroundBrush",radius:0,opacity:.6);
        Box(0,741,1920,339,"GlassWindowBrush",radius:0,opacity:.6);
        Box(0,741,1920,339,border:"GlassInnerLineBrush",radius:0,opacity:.6).BorderThickness=new Thickness(0,1,0,0);
        var values=new[]{"Action / Adventure","26/05/2026","★ 84","🏆 6 / 37 (16%)","9h 04m","53 GB","Steam"};
        var positions=new[]{400d,654,823,937,1155,1286,1430};
        var widths=new[]{237d,153,95,201,114,128,190};
        for(int i=0;i<values.Length;i++){
            Text(values[i],positions[i],760,widths[i],23,bold:true);
            if(i>0)Box(positions[i]-16,761,1,27,"GlassInnerLineBrush",radius:0);
        }
        for(int i=0;i<9;i++){
            double x=69+i*225;const double y=825,w=202,h=202;
            int variant=i==0?3:i<4?i-1:i;
            Art(x,y,w,h,variant,radius:10);
            Box(x,y,w,27,radius:0).Background=B("#DB12354B");
            Text("Steam",x+12,y+5,w-24,14,bold:true);
            if(i is 4 or 6)Text("↓",x+w-35,y+34,32,30,bold:true);
            Box(x,y,w,h,border:i==0?"FocusGameBorderBrush":"AnikiSettingsFlatRowLine",thickness:i==0?4:1,radius:10);
            if(i==0)Sheen(x,y,w,h,4,10);
        }

        TopBarFocus();
    }
    internal static void ApplyContext(DependencyObject root,string? resource)
    {
        foreach(var element in ExpertPreviewTarget.Elements(root))
            if(element.Tag is string tag && tag.StartsWith("Context:"))
                element.Visibility=tag[8..]==resource?Visibility.Visible:Visibility.Collapsed;
    }
    internal static FrameworkElement Create(string scene,bool simplified=false)
    {
        var builder=new CurrentColorPreviewScenes();ExpertPreviewTarget.SetScene(builder.root,scene);
        switch(scene){case "Mes jeux":builder.MyGames();break;case "Mes jeux bandeau":builder.MyGamesStrip();break;case "Bibliothèque":builder.Library();break;case "Accueil":builder.Home();break;case "Profil":builder.Profile();break;case "Réglages":builder.Settings();break;case "Store":builder.Store();break;case "Packs":builder.CommunityPacks();break;case "Amis":builder.FriendProfile();break;case "Social":builder.Social();break;case "Messages":builder.Messages();break;case "Vocal":builder.Voice(false);break;case "Serveurs":builder.Voice(true);break;case "Panneaux":builder.QuickMenu();break;case "Raccourcis":builder.Menu(true);break;default:builder.Details();break;}
        ApplyContext(builder.root,null);
        return new Viewbox{Stretch=Stretch.Uniform,Child=builder.root};
    }
}
