using AnikiVisualPackCreator.Localization;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FlowDirection=System.Windows.FlowDirection;
using FontFamily=System.Windows.Media.FontFamily;
using Pen=System.Windows.Media.Pen;
namespace AnikiVisualPackCreator.Services;

// Shared, code-native scene reconstruction. Artwork under the UI is always the
// user's cropped asset; example game art belongs to the preview only.
internal sealed class CurrentVisualPackPreview
{
    readonly DrawingContext dc;
    readonly bool fr=LocalizationService.ActiveLanguage=="fr";
    static readonly Brush White=B("#F4F4F1"),Muted=B("#B8B9B6"),Gold=B("#C9A96A"),Line=B("#44423F"),Card=B("#22201E");
    static BitmapSource? example,hub;
    // Image of the Home profile card, already cropped (null: plain card)
    readonly BitmapSource? profileCard;
    CurrentVisualPackPreview(DrawingContext context,BitmapSource? homeProfileCard){dc=context;profileCard=homeProfileCard;}
    static Brush B(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    string L(string french,string english)=>CreatorPreviewText.Get(english);
    void Text(string text,double size,double x,double y,double max=1800,Brush? brush=null,bool bold=false)
    {
        var f=new FormattedText(CreatorPreviewText.Get(text),CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            new Typeface(AnikiVisualPackCreator.Infrastructure.UiFont.Family,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),
            size,brush??White,1){MaxTextWidth=Math.Max(1,max),MaxTextHeight=size*1.5,Trimming=TextTrimming.CharacterEllipsis};
        dc.DrawText(f,new Point(x,y));
    }
    void Paragraph(string text,double size,double x,double y,double width,int lines=2,Brush? brush=null)
    {
        var f=new FormattedText(CreatorPreviewText.Get(text),CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            AnikiVisualPackCreator.Infrastructure.UiFont.Regular,size,brush??Muted,1){MaxTextWidth=width,MaxTextHeight=size*1.6*lines,Trimming=TextTrimming.WordEllipsis};
        dc.DrawText(f,new Point(x,y));
    }
    void Rect(double x,double y,double w,double h,Brush? fill=null,double radius=15,Brush? border=null,double thickness=1.5)=>
        dc.DrawRoundedRectangle(fill,border==null?null:new Pen(border,thickness),new Rect(x,y,w,h),radius,radius);
    void Rule(double x,double y,double w)=>dc.DrawLine(new Pen(Line,1.5),new Point(x,y),new Point(x+w,y));
    void Avatar(double x,double y,double radius=28)
    {
        dc.DrawEllipse(B("#1C2B3D"),new Pen(Muted,1.5),new Point(x,y),radius,radius);
        dc.PushClip(new EllipseGeometry(new Point(x,y),radius-2,radius-2));
        dc.DrawEllipse(B("#A7BDD0"),null,new Point(x,y-radius*.22),radius*.30,radius*.35);
        dc.DrawEllipse(B("#A7BDD0"),null,new Point(x,y+radius*.76),radius*.64,radius*.51);dc.Pop();
    }
    static BitmapSource Image(string path)
    {
        var b=new BitmapImage(new Uri("pack://application:,,,/AnikiPackCreator;component/"+path,UriKind.Absolute));b.Freeze();return b;
    }
    void Art(double x,double y,double w,double h,int variant=0,double radius=16)
    {
        example??=Image("Assets/ColorPackPreviewBackground.jpeg");
        hub??=Image("Assets/PreviewOverlays/HubView.png");
        var brush=(variant%3) switch {
            1=>new ImageBrush(hub){ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Viewbox=new Rect(216/1920.0,556/1080.0,727/1920.0,316/1080.0),Stretch=Stretch.UniformToFill},
            2=>new ImageBrush(hub){ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Viewbox=new Rect(987/1920.0,556/1080.0,711/1920.0,316/1080.0),Stretch=Stretch.UniformToFill},
            _=>new ImageBrush(example){Stretch=Stretch.UniformToFill}};RenderOptions.SetBitmapScalingMode(brush,BitmapScalingMode.Fant);
        Rect(x,y,w,h,brush,radius);
    }
    // Square game covers of Assets/Covers, decoded once
    static readonly Dictionary<int,BitmapSource> covers=new();
    const int Oblivion=1,MarioLuigi=2,Metro=3,Yakuza0=4,SkullBones=5,Witcher3=6,MetalGear=7,Mafia2=8,Sifu=9,BlackFlag=10;
    void Cover(double x,double y,double w,double h,int game,double radius=16)
    {
        if(!covers.TryGetValue(game,out var image)){
            var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.DecodePixelWidth=512;
            bitmap.UriSource=new Uri($"pack://application:,,,/AnikiPackCreator;component/Assets/Covers/{game}.jpg",UriKind.Absolute);bitmap.EndInit();bitmap.Freeze();
            covers[game]=image=bitmap;
        }
        var brush=new ImageBrush(image){Stretch=Stretch.UniformToFill};RenderOptions.SetBitmapScalingMode(brush,BitmapScalingMode.HighQuality);
        Rect(x,y,w,h,brush,radius);
    }
    void Footer(string text,bool dots=false)
    {
        Rect(0,1008,1920,72,new LinearGradientBrush(Color.FromArgb(185,40,38,36),Color.FromArgb(170,28,27,25),90),0);
        Rule(0,1008,1920);Text(text,19,fr?1120:1160,1032,730);
        if(dots)for(int i=0;i<5;i++)dc.DrawEllipse(i==0?White:B("#575654"),null,new Point(925+i*22,1044),4,4);
    }
    void Section(string title,double x,double y)
    {
        Rect(x,y+5,4,24,Gold,2);Text(title,23,x+20,y,800,bold:true);
    }
    void Toggle(double x,double y,bool on=true)
    {
        Rect(x,y,46,24,null,12,White,2);dc.DrawEllipse(on?Gold:White,null,new Point(x+(on?32:12),y+12),8,8);
    }
    void Settings()
    {
        TopBar(MainTabs,MainTabXs,"Settings",settings:true);
        // Sections spread evenly whatever the length of their translation
        string[] sections={"General","Startup","Appearance","Games","In-game","Audio and video","Controls","Steam","Notifications","System"};
        void Trigger(string key,double x){Rect(x-11,95,22,25,B("#C9CDD1"),4);Center(key,11,x,107.5,B("#22201E"),true);}
        double size=21,used=0;foreach(var section in sections)used+=Measure(section,size,true);
        if(used>1190){size*=1190/used;used=1190;}
        var gap=Math.Min(40,(1470-used)/(sections.Length-1));var left=960-(used+gap*(sections.Length-1))/2;
        Trigger("LT",left-43);
        for(int i=0;i<sections.Length;i++){Text(sections[i],size,left,108-size*.67,400,i==0?White:Gold,true);left+=Measure(sections[i],size,true)+gap;}
        Trigger("RT",left-gap+43);

        Text("General",33,70,167,1000,bold:true);Text("Profile",19,1850-Measure("Profile",19),181,300);
        Rule(70,231,1780);dc.DrawLine(new Pen(White,1.5),new Point(1060,244),new Point(1060,996));

        // The list runs under the footer: the last row is cut like in the theme
        dc.PushClip(new RectangleGeometry(new Rect(60,240,980,756)));
        void Row(string label,double y,string? value=null,bool list=false,bool focus=false,bool disabled=false)
        {
            if(disabled)dc.PushOpacity(.4);
            Rect(71,y,949,69,focus?B("#2F2D2A"):B("#22201E"),14,focus?Gold:Line,focus?2:1.5);
            var end=905.0;
            if(value==null)Toggle(952,y+22);
            else{var right=list?957:999;var width=Measure(value,20);end=right-width;Text(value,20,end,y+21,width+4);if(list)Icon("\uE70D",10,985,y+35);}
            Text(label,21,92,y+20,end-112);
            if(disabled)dc.Pop();
        }
        Section("Profile",90,268);
        Row("User name",314,"Player",focus:true);Row("Use Steam profile picture",390);
        Row("Choose an avatar",466,"Avatar Default",true,disabled:true);Row("Include hidden games",542);
        Section("Screen saver",90,638);
        Row("Enable Aniki screensaver",684);Row("Screensaver idle delay",760,"30 min",true);
        Row("Games shown in screensaver",836,"Installed Games",true);Row("Time per game",912,"15 sec",true);
        Rect(71,988,949,69,B("#22201E"),14,Line);
        dc.Pop();

        Text("User name",29,1098,266,740,bold:true);
        Paragraph("Sets the name displayed in the Aniki ReMake theme. It does not change your Steam account name.",21,1098,320,735,4,White);
        ButtonHints(1865,1044,("Back",["B"]),("Select",["A"]),("Switch section",["LT","/","RT"]),("Contents / search",["Y"]));
    }
    void Profile()
    {
        // Profile: header with level and trophies, section list, then the overview cards
        var glass=new SolidColorBrush(Color.FromArgb(205,34,32,30));
        Avatar(123,143,58);dc.DrawEllipse(null,new Pen(Gold,4),new Point(123,143),60,60);
        Text("Player",46,213,90,700,bold:true);
        var badge=Measure("RPG fan",16)+28;
        Rect(213,162,badge,34,B("#22201E"),9,Line,1);Text("RPG fan",16,227,169,badge,Muted);
        Rect(222+badge,162,Measure("Afternoon player",16)+28,34,B("#22201E"),9,Gold,1.5);Text("Afternoon player",16,236+badge,169,300);
        Text("Level",15,1113,160,120,Muted);
        dc.DrawGeometry(Gold,null,Geometry.Parse("M1131,193 L1136,204 L1148,205 L1139,213 L1142,225 L1131,219 L1120,225 L1123,213 L1114,205 L1126,204 Z"));
        Text("101",32,1160,188,90,bold:true);
        Text("Next level",13,1238,180,120,Muted);Text("19%",13,1382,180,40);
        Rect(1238,204,170,4,B("#5A5855"),2);Rect(1238,204,32,4,Gold,2);
        dc.DrawLine(new Pen(Line,1.5),new Point(1435,162),new Point(1435,222));
        var cups=new[]{B("#D8DDE3"),Gold,B("#AEB4BA"),B("#C08A4E")};var counts=new[]{"47","1293","1625","1156"};
        for(int i=0;i<4;i++){var x=1465+i*103;Rect(x,182,22,18,cups[i],5);Rect(x+7,200,8,7,cups[i],1);Text(counts[i],22,x+34,178,80,bold:true);}
        Rule(60,242,1800);

        // Section list, the current one framed
        void Nav(string label,double y,bool active=false)
        {
            if(active)Rect(60,y-28,380,56,B("#2F2D2A"),8,White,2);
            Rect(80,y-11,20,22,null,5,active?Gold:Muted,2);Text(label,22,130,y-16,290,active?Gold:Muted);
        }
        void Group(string label,double y)=>Text(label,14,78,y,300,Muted);
        Nav("Profile",285,true);Rule(76,326,350);
        Group("Gaming",345);Nav("Activity",397);Nav("Playtime",457);Nav("Your year",517);
        Group("Achievements",569);Nav("Achievements",621);Nav("Progress",681);
        Group("Library",733);Nav("Collection",785);Nav("To play",845);Nav("Storage",905);

        // Last played
        Art(502,263,546,286,0,20);dc.PushClip(new RectangleGeometry(new Rect(502,263,546,286),20,20));
        Rect(502,263,546,286,new LinearGradientBrush(Color.FromArgb(20,0,0,0),Color.FromArgb(225,0,0,0),90),0);dc.Pop();
        Rect(502,263,546,286,null,20,Gold,3);Cover(527,407,120,120,Yakuza0,10);
        Text("Last played",16,667,438,340,Gold,true);Text("Yakuza 0",28,667,464,360,bold:true);Text("2d ago  ·  5h 21m",17,667,506,340,Muted);

        // Latest achievement
        Rect(502,563,546,97,glass,18,Gold,1);Cover(520,578,70,66,Witcher3,8);
        Text(CreatorPreviewText.Get("LATEST ACHIEVEMENT")+"  ·  The Witcher 3",14,633,587,400,Muted);Text("A new beginning",24,633,612,290);Text("25/10/2026",17,936,604,100,Muted);

        // Collection
        Rect(502,676,546,276,glass,18,Gold,1);
        Text("Collection",13,529,770,200);Text("509",38,529,792,200,bold:true);Text("Total Games",14,529,842,200);
        Cover(900,748,108,108,MetalGear,8);Cover(825,760,108,108,Oblivion,8);Cover(750,772,108,108,Yakuza0,8);

        // Top 3 of the year
        Rect(1063,263,784,435,glass,22,Gold,1);Section("Top 3 of the year",1093,290);var by=Measure("by playtime",15);Text("by playtime",15,1818-by,297,by+4,Muted);
        void Podium(double x,double y,double size,int game,string rank,string name,string time,bool first=false)
        {
            Cover(x,y,size,size,game,10);if(first)Rect(x,y,size,size,null,10,Gold,3);
            Rect(x+10,y+10,38,26,B("#2F2D2A"),7);Text(rank,15,x+18,y+13,40,bold:true);
            Fit(name,18,x+size/2,y+size+22,size+60,first?Gold:White);Fit(time,15,x+size/2,y+size+45,size,Muted,false);
        }
        Podium(1125,422,194,Witcher3,"#2","The Witcher 3","52h 53m");Podium(1341,362,234,Yakuza0,"#1","Yakuza 0","59h 38m",true);Podium(1608,452,165,Sifu,"#3","Sifu","33h 25m");

        // Player figures
        void Figure(double x,double y,string label,string value)
        {
            Rect(x,y,384,111,glass,18,Gold,1);dc.DrawEllipse(null,new Pen(Gold,2),new Point(x+42,y+56),14,14);
            Text(label,15,x+78,y+30,290,Muted);Text(value,Math.Min(26,26*285/Measure(value,26)),x+78,y+52,295);
        }
        Figure(1063,714,"Player profile","Afternoon player");Figure(1463,714,"Your time slot","Sunday, 12 PM – 3 PM");
        Figure(1063,841,"Active days","9");Figure(1463,841,"Played this year","308h 30m");
        Footer(L("LB / RB Changer de section       Ⓑ Retour","LB / RB Switch section       Ⓑ Back"));
    }
    void Store()
    {
        TopBar(MainTabs,MainTabXs,"Store");
        var cats=new[]{"Featured","For You","Events","Deals","Upcoming","Browse"};
        Text("LT",16,586,99,40,Muted,true);
        // Sections spread evenly whatever the length of their translation
        double size=20,used=0;foreach(var cat in cats)used+=Measure(cat,size,true);
        if(used>640){size*=640/used;used=640;}
        var catX=630.0;var catGap=(735-used)/(cats.Length-1);
        for(int i=0;i<cats.Length;i++){Text(cats[i],size,catX,96,260,i==4?Gold:Muted,true);catX+=Measure(cats[i],size,true)+catGap;}
        Text("RT",16,1380,99,50,Muted,true);
        Section(L("À venir","Upcoming"),109,184);
        Rect(1533,178,276,48,Card,16,Line,2);Text(L("⚲  Date de sortie    ›","⚲  Release Date    ›"),18,1552,191,245,bold:true);
        var titles=new[]{"Yakuza 0 Director’s Cut","007: Everything or Nothing","Marvel Tōkon: Fighting Souls","Yakuza Kiwami"};
        for(int i=0;i<4;i++){
            var x=i==0?234:251;var y=265+i*198;var w=i==0?1453:1418;
            Rect(x,y,w,156,Card,22,i==0?Gold:Line,i==0?3:2);Art(x+3,y+3,363,150,i,19);
            Text(titles[i],27,x+391,y+21,w-420,bold:true);
            Paragraph(L("Découvrez une nouvelle aventure, explorez un monde riche et retrouvez vos personnages préférés.",
                "Discover a new adventure, explore a rich world and meet your favorite characters."),16,x+391,y+66,w-430,2);
            Text("▦  2026-11-12",19,x+391,y+116,500,Muted);
        }
        Footer(L("LT / RT Changer de section       Ⓐ Choisir","LT / RT Switch section       Ⓐ Select"),true);
    }
    void Friends()
    {
        // Social page: top bar with Social active, title and count, own profile, menu, friends grouped by status
        TopBar(MainTabs,MainTabXs,"Social");
        var title=new FormattedText(CreatorPreviewText.Get("Social"),CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            new Typeface(AnikiVisualPackCreator.Infrastructure.UiFont.Family,FontStyles.Normal,FontWeights.Light,FontStretches.Normal),44,White,1);
        dc.DrawText(title,new Point(140,125));Text("☺ 3",24,140+title.Width+24,140,120,Muted);
        Avatar(1617,151,26);Text("Player",22,1657,128,200,White,true);Text("Online",16,1657,158,200,Muted);
        Rule(140,196,1640);
        var green=B("#35D06A");
        void Menu(string label,double y,string count="",bool selected=false,bool dot=false){
            if(dot)dc.DrawEllipse(green,null,new Point(170,y+31),6,6);
            else dc.DrawEllipse(null,new Pen(selected?White:Muted,1.5),new Point(170,y+31),9,9);
            Text(label,22,210,y+16,260,selected?White:Muted);Text(count,18,511,y+19,40,selected?White:Muted);
        }
        Menu("Online",230,"3",true,true);Menu("All",296);Menu("Steam",362);Rule(140,437,400);Menu("Messages",450);Menu("Refresh",516);
        void Friend(double y,string name,string status,int game,bool focus=false,bool online=true,bool dim=false){
            if(online)dc.DrawEllipse(green,null,new Point(604,y+46),6,6);
            Rect(633,y,1145,92,Card,6,focus?White:Line,focus?3:2);Cover(635,y+2,90,88,game,4);
            if(dim)Rect(635,y+2,90,88,new SolidColorBrush(Color.FromArgb(150,5,8,13)),4);
            Text(name,24,748,y+18,800,dim?Muted:White);Text(status,17,748,y+52,800,Muted);
            dc.DrawEllipse(null,new Pen(Muted,1.5),new Point(1737,y+46),13,13);
        }
        Text("IN GAME · 1",15,633,267,400,Muted,true);
        Friend(295,"Player 2","Yakuza 0",Yakuza0,true);
        Text("ONLINE · 2",15,633,410,400,Muted,true);
        Friend(438,"Player 3","Online",Witcher3);Friend(540,"Player 4","Online",MetalGear);
        Text("OFFLINE · 2",15,633,655,400,Muted,true);
        Friend(683,"Player 5","Offline",Sifu,online:false,dim:true);Friend(785,"Player 6","Offline",Metro,online:false,dim:true);
        Footer("Ⓨ Status     Ⓐ Select     Ⓑ Back");
    }
    // Theme top bar: profile, page tabs, status icons and clock
    void TopBar(string[] tabs,double[] xs,string selected,bool underline=false,bool settings=false)
    {
        Rect(0,0,1920,80,new LinearGradientBrush(Color.FromArgb(215,37,36,34),Color.FromArgb(215,33,32,30),90),0);
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(90,201,175,120)),1.5),new Point(0,79),new Point(1920,79));
        if(settings)Text("Settings",27,30,19,480,bold:true);
        else{
            Avatar(58,38);dc.DrawEllipse(B("#3FB950"),new Pen(B("#22201E"),2),new Point(81,60),6,6);
            Text("Player",25,97,12,300,bold:true);Text("Online",15,97,44,280,Muted);
        }
        for(int i=0;i<tabs.Length;i++){
            Text(tabs[i],21,xs[i],26,200,tabs[i]==selected?Gold:White,true);
            if(underline&&tabs[i]==selected)Rect(xs[i]+4,58,76,3,Gold,1);
            if(tabs[i]=="Social"){var badge=xs[i]+Measure("Social",21,true)+22;dc.DrawEllipse(null,new Pen(Gold,1.5),new Point(badge,40),12,12);Center("9",14,badge,40,Gold);}
        }
        // The Settings page keeps only the screen, battery and clock
        if(!settings){
            Icon("\uEA8F",26,1521,40);dc.DrawEllipse(B("#22201E"),new Pen(Gold,1.5),new Point(1527,30),10,10);Center("3",12,1527,30,Gold);
            Text("🏆",22,1571,24,40,White);Icon("\uE767",26,1640,40);Icon("\uE7F6",26,1702,40);
        }
        Icon("\uE7F4",26,1750,40);
        Rect(1780,29,37,18,null,8,White,1.5);Rect(1818,34,2,8,White,1);Center("100",11,1798.5,38,White,true);
        Text("14:02",20,1834,25,80,White);
    }
    // Text centred on a point (badges, round buttons)
    void Center(string text,double size,double cx,double cy,Brush? brush=null,bool bold=false,FontFamily? font=null)
    {
        var f=new FormattedText(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            new Typeface(font??AnikiVisualPackCreator.Infrastructure.UiFont.Family,FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),size,brush??White,1);
        dc.DrawText(f,new Point(cx-f.Width/2,cy-f.Height/2));
    }
    void Icon(string glyph,double size,double cx,double cy,Brush? brush=null)=>Center(glyph,size,cx,cy,brush,false,new FontFamily("Segoe MDL2 Assets"));
    double Measure(string text,double size,bool bold=false)=>new FormattedText(CreatorPreviewText.Get(text),CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
        new Typeface(AnikiVisualPackCreator.Infrastructure.UiFont.Family,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),size,White,1).Width;
    static readonly string[] MainTabs={"Home","My games","Library","Apps","Social","Store","Settings"};
    static readonly double[] MainTabXs={537,650,800,939,1049,1200,1315};
    void Home()
    {
        // Home: profile card (Signature style), then the default overview cards
        TopBar(MainTabs,MainTabXs,"Home");
        HomeProfileCard();
        HomeArtCard(70,529,501,422,0,"Continue","Yakuza 0","0m  ·  "+CreatorPreviewText.Get("Yesterday"),34);
        HomeArtCard(601,529,616,202,1,"Friends",string.Format(CreatorPreviewText.Get("{0} is playing {1}"),CreatorPreviewText.Get("Player 2"),"007: Everything or Nothing"),CreatorPreviewText.Get("Right now"),20,0);
        HomeArtCard(601,749,616,202,2,"Captures","Marvel Tōkon: Fighting Souls",null,20,3);
        HomeInfoCard(529,"Batteries");
        Icon("\uE7FC",20,1265,605,Muted);Text("No controller connected",17,1284,593,540,Muted);
        HomeInfoCard(676,"Latest notification");
        dc.DrawEllipse(B("#2C2A28"),null,new Point(1283,751),27,27);Icon("\uE7BF",22,1283,751);
        dc.DrawEllipse(B("#D9BE8A"),null,new Point(1305,731),10,10);Center("3",12,1305,731,B("#22201E"),true);
        Text("Wishlist deal",19,1324,722,510,White,true);
        Text(string.Format(CreatorPreviewText.Get("{0} from your wishlist is now {1} off."),"Yakuza Kiwami","-70%"),15,1324,747,510,Muted);
        Text("21/12/2026 10:11",12,1324,769,300,Muted);
        HomeInfoCard(822,"Storage");
        string[] drives={"C:   90 GB","D:   12 GB","E:   232 GB","F:   88 GB","G:   910 GB"};
        string[] rings={"#D9534F","#D9534F","#3FB950","#F0941F","#3FB950"};
        for(int i=0;i<drives.Length;i++){
            var x=1272+i%4*144;var y=879+i/4*38;var warn=rings[i]!="#3FB950";
            dc.DrawEllipse(null,new Pen(B(rings[i]),2.5),new Point(x,y),14.5,14.5);Rect(x-7,y-4,14,8,null,3,White,1.5);
            Text(drives[i],15,x+24,y-11,115,warn?B("#F0941F"):White,true);
        }
        HomeFooter();
    }
    // Profile card at its place on Home: same shades as the theme over the pack's image
    void HomeProfileCard()
    {
        var card=new Rect(392,146,1136,308);var cardColor=Color.FromRgb(34,32,30);
        dc.PushClip(new RectangleGeometry(card,20,20));
        dc.DrawRectangle(new SolidColorBrush(cardColor),null,card);
        if(profileCard!=null)dc.DrawImage(profileCard,card);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x3D,0,0,0)),null,card);
        GradientStop S(byte alpha,double offset,bool tint=false)=>new(tint?Color.FromArgb(alpha,cardColor.R,cardColor.G,cardColor.B):Color.FromArgb(alpha,0,0,0),offset);
        dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection{S(0,0,true),S(0,.40,true),S(0x18,.50,true),S(0x42,.60,true),S(0x82,.70,true),S(0xC9,.80,true),S(0xF2,.88,true),S(0xFF,.93,true),S(0xFF,1,true)},0),null,card);
        dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection{S(0x96,0),S(0x52,.30),S(0x18,.52),S(0x08,.70),S(0,1)},0),null,card);
        dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection{S(0,.24),S(0x30,.58),S(0xB8,1)},90),null,card);
        dc.Pop();
        Rect(card.X,card.Y,card.Width,card.Height,null,20,Gold,2.5);
        Text("🏆",48,438,176,80,B("#E8BE3C"));
        Text("Player",28,434,253,500,White,true);Text("RPG fan",18,434,289,300,White);
        var chip=Measure("Level 101",14,true)+30;
        Rect(434,321,chip,30,null,15,White,1.2);Text("Level 101",14,449,326,chip,White,true);
        var chipX=434+chip+9;var play=Math.Min(330,Measure("Total play time: 465d 7h",14,true)+30);
        Rect(chipX,321,play,30,null,15,White,1.2);Text("Total play time: 465d 7h",14,chipX+15,326,play-20,White,true);
        var glass=new SolidColorBrush(Color.FromArgb(70,0,0,0));var edge=new SolidColorBrush(Color.FromArgb(90,255,255,255));
        Rect(424,366,579,66,glass,12,edge,1.2);
        string[] tl={"Top platform","Top franchise","Top tag"};string[] tv={"Steam","Call of Duty","Action"};double[] tx={494,675,878};
        for(int i=0;i<3;i++){Text(tl[i],12,tx[i],381,i==2?118:125,Muted);Text(tv[i],14,tx[i],398,i==2?118:125,White,true);}
        foreach(var x in new[]{620.0,806.0})dc.DrawLine(new Pen(edge,1.2),new Point(x,379),new Point(x,419));
        string[] sl={"Total Games","Installed","Favorite","Monthly play time","Played this month","Completed Games"};
        string[] sv={"514","30","24","1h 45m","4","47"};
        for(int i=0;i<6;i++){var x=1107+i%2*197;var y=192+i/2*74.5;Rect(x,y,187,66,glass,10,Line,1.2);Text(sl[i],12,x+11,y+10,170,White);Text(sv[i],21,x+11,y+28,170,White,true);}
    }
    void HomeArtCard(double x,double y,double w,double h,int art,string label,string title,string? detail,double size,int dot=-1)
    {
        Art(x,y,w,h,art,20);
        Rect(x,y,w,h,new LinearGradientBrush(new GradientStopCollection{new(Color.FromArgb(0,0,0,0),.35),new(Color.FromArgb(225,0,0,0),1)},90),20,Line,1.5);
        var tx=x+(size>30?26:19);var bottom=y+h-(size>30?47:15);
        if(detail!=null){bottom-=20;Text(detail,size>30?17:14,tx,bottom,w-60,Muted);}
        var ty=bottom-size*1.35-(size>30?6:0);Text(title,size,tx,ty,w-(dot<0?50:130),White,true);
        Text(label,15,tx,ty-23,w-60,B("#D9BE8A"),true);
        if(dot>=0){var dx=x+w-94;for(int i=0;i<5;i++){var dw=i==dot?20:8;Rect(dx,y+h-24,dw,4,i==dot?B("#D9BE8A"):B("#8A8D90"),2);dx+=dw+4;}}
    }
    void HomeInfoCard(double y,string title)
    {
        Rect(1235,y,616,129,new SolidColorBrush(Color.FromArgb(235,34,32,30)),20,Line,1.5);
        Text(title,15,1256,y+12,560,B("#D9BE8A"),true);
    }
    // Controller hints laid out from the right edge, so longer translations keep their place
    void ButtonHints(double right,double cy,params (string Label,string[] Keys)[] hints)
    {
        foreach(var (label,keys) in hints){
            var w=Measure(label,18);Text(label,18,right-w,cy-12,w+4);right-=w+10;
            for(int i=keys.Length-1;i>=0;i--){
                if(keys[i]=="/"){Center("/",18,right-4,cy,Muted);right-=14;continue;}
                if(keys[i].Length==1){dc.DrawEllipse(White,null,new Point(right-15,cy),15,15);Center(keys[i],17,right-15,cy,B("#22201E"),true);right-=34;}
                else{Rect(right-32,cy-16,32,32,White,7);Center(keys[i],15,right-16,cy,B("#22201E"),true);right-=36;}
            }
            right-=36;
        }
    }
    // Button with a second action when held; the text shrinks to fit when a language needs more room
    void HoldHint(string glyph,double cx,double cy,string label,string hold,double max=250)
    {
        dc.DrawEllipse(White,null,new Point(cx,cy),15,15);Icon(glyph,15,cx,cy,B("#22201E"));
        Text(label,Math.Min(18,18*(max-4)/Measure(label,18)),cx+28,cy-23,max);
        var second=CreatorPreviewText.Get("Hold")+": "+CreatorPreviewText.Get(hold);
        Text(second,Math.Min(13,13*(max-4)/Measure(second,13)),cx+28,cy+3,max,Muted);
    }
    void HomeFooter()
    {
        HoldHint("\uE7C4",58,1050,"Notification Center","Quick Launch");
        HoldHint("\uE700",58+28+Math.Max(Measure("Notification Center",18),170)+40,1050,"Menu","Power");
        for(int i=0;i<8;i++)dc.DrawEllipse(i==0?White:B("#575654"),null,new Point(883+i*22,1035),4,4);
        var arrow=new StreamGeometry();using(var g=arrow.Open()){g.BeginFigure(new Point(943,1060),true,true);g.LineTo(new Point(977,1060),true,false);g.LineTo(new Point(960,1069),true,false);}
        dc.DrawGeometry(White,null,arrow);
        ButtonHints(1880,1050,("Select",["A"]),("Switch section",["LT","/","RT"]),("Edit Home",["X"]));
    }
    void MyGames()
    {
        // My games (Spotlight): same vignette and shades as the theme, game header, then the cover row
        GradientStop Stop(string color,double offset)=>new((Color)ColorConverter.ConvertFromString(color),offset);
        const string s0="#F0000000",s1="#90000000",s2="#500F0C10",s3="#20000000",s4="#00000000";
        dc.DrawRectangle(new RadialGradientBrush(new GradientStopCollection{Stop(s4,0),Stop(s4,.42),Stop(s2,.58),Stop(s1,.72),Stop(s0,1)})
            {Center=new Point(.85,.45),GradientOrigin=new Point(.85,.45),RadiusX=.75,RadiusY=1.05},null,new Rect(0,0,1920,1080));
        dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection{Stop(s1,0),Stop(s2,.35),Stop(s3,.6),Stop(s4,.85)},new Point(0,1),new Point(0,0)),null,new Rect(0,480,1920,600));
        dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection{Stop(s1,0),Stop(s2,.3),Stop(s4,.5)},new Point(0,0),new Point(1,0)),null,new Rect(0,0,1920,1080));
        TopBar(MainTabs,MainTabXs,"My games");
        Text("YAKUZA 0",92,150,300,900,White,true);
        Rect(1810,322,130,47,new SolidColorBrush(Color.FromArgb(170,34,32,30)),4);Text("18+",32,1851,323,69,White,true);
        Text("Action  ·  2025",21,152,448,700,Muted);

        var chipX=150.0;
        void Chip(string icon,string text)
        {
            var w=Measure(text,18)+58;Rect(chipX,491,w,37,B("#A6181715"),10,Line,1);
            if(icon=="🏆")Center(icon,17,chipX+23,509.5);else Icon(icon,17,chipX+23,509.5);
            Text(text,18,chipX+41,497,w);chipX+=w+10;
        }
        Chip("\uE823","2h 3m");Chip("\uE81C",string.Format(CreatorPreviewText.Get("Played on {0}"),"25/10"));Chip("🏆","1 / 59");Chip("\uE8F1","Steam");
        Paragraph("Discover a new adventure, explore a rich world and meet your favorite characters.",19,152,544,740,3,White);

        Rect(151,649,208,48,null,14,B("#605E5A"),1.5);Fit("Play",22,255,673,190);
        Rect(375,649,208,48,null,14,B("#605E5A"),1.5);Fit("Details",22,479,673,190);
        string[] actions={"\uE712","\uE70B","\uE714"};
        for(int i=0;i<3;i++){Rect(607+i*64,649,48,48,null,14,B("#605E5A"),1.5);Icon(actions[i],21,631+i*64,673);}

        Cover(144,758,255,246,Yakuza0,12);Rect(144,758,255,246,null,12,Gold,3);
        int[] row={Witcher3,Oblivion,BlackFlag,Sifu};for(int i=0;i<4;i++)Cover(433+i*283,763,243,235,row[i],12);
        HoldHint("\uE7C4",1538,1050,"Notification Center","Quick Launch",1748-1566);HoldHint("\uE700",1776,1050,"Menu","Power",112);
    }
    void Captures()
    {
        // Capture gallery: its own tabs, title, sort, then a grid of games
        TopBar(new[]{"By game","Recent","Favorites","Manage"},new double[]{651,837,1003,1188},"By game",true);
        Text("A N I K I",11,146,112,200,Muted,true);
        var title=new FormattedText(CreatorPreviewText.Get("CAPTURE"),CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            new Typeface(AnikiVisualPackCreator.Infrastructure.UiFont.Family,FontStyles.Normal,FontWeights.Bold,FontStretches.Normal),34,White,1);
        dc.DrawText(title,new Point(146,127));Text("GALLERY",34,146+title.Width+10,127,400,Gold,true);
        Rect(146,184,229,46,Gold,12);Text("Sort: Latest capture",19,164,193,210,B("#22201E"),true);
        Text("63 games · 1249 captures",19,1553,145,240,Muted);
        string[] counts={"1 captures","1 captures","27 captures","10 captures","31 captures","3 captures","42 captures","1 captures","17 captures","9 captures"};
        int[] games={Yakuza0,Witcher3,Oblivion,MarioLuigi,MetalGear,Sifu,Mafia2,BlackFlag,Metro,SkullBones};
        for(int i=0;i<10;i++){var x=146+(i%5)*336;var y=246+(i/5)*380;Cover(x,y,296,296,games[i],8);Text(counts[i],15,x+2,y+333,280,Muted);}
        Text("▶",36,1851,481,50,Gold);
        Footer("LB / RB Tabs     LT / RT Sort     Ⓨ Refresh media     Ⓑ Back     Ⓐ Select");
    }
    void Achievements()
    {
        // Achievements: profile, level and score, current sort, then the games in a framed list
        Avatar(130,95,48);dc.DrawEllipse(null,new Pen(Muted,2),new Point(130,95),49,49);
        Text("Achievements",36,202,48,600,White,true);
        Text("★",24,205,104,40,Gold);Text("Level 101",22,252,108,200,White,true);
        Rect(384,121,200,6,B("#3A3835"),3);Rect(384,121,38,6,Gold,3);Text("19%",18,596,112,80,Muted);
        Rect(1271,67,558,56,Card,12,Line,2);Text("215760",24,1290,79,140,White,true);
        dc.DrawLine(new Pen(Line,1.5),new Point(1392,79),new Point(1392,111));
        Text("🏆 47    🏆 1293    🏆 1625    🏆 1156",22,1408,81,410,White);
        Text("All  ·  Sort Order : Last Unlock  ·  All",21,204,192,900,White);
        Rect(80,277,60,60,Card,12);Text("⚙",26,96,287,40,White);Rect(80,355,60,60,Card,12);Text("☺",24,97,366,40,White);
        Rect(185,242,1550,736,new SolidColorBrush(Color.FromArgb(235,34,32,30)),24,Line,2);
        string[] titles={"Metal Gear Solid V: The Phantom Pain","Yakuza 0","Mafia II: Definitive Edition","The Witcher 3: Wild Hunt"};int[] games={MetalGear,Yakuza0,Mafia2,Witcher3};
        string[] percents={"7%","56%","12%","67%"};double[] fills={7,56,12,67};
        string[] trophies={"🏆 0     🏆 0     🏆 4","🏆 1     🏆 2     🏆 2","🏆 0     🏆 1     🏆 5","🏆 1     🏆 10     🏆 1"};
        for(int i=0;i<4;i++){
            var y=262+i*178;var focus=i==1;
            Rect(203,y,1498,158,Card,14,focus?Gold:Line,focus?2.5:2);
            Cover(225,y+13,132,132,games[i],2);
            Text(titles[i],26,368,y+44,800,White,true);
            Rect(368,y+84,96,34,B("#262422"),6);Text("Steam",18,381,y+89,80,White,true);Text("5 Sep 2026",19,478,y+90,200,Muted);
            Text(percents[i],22,1432-percents[i].Length*13,y+56,80,White,true);
            Rect(1322,y+94,110,7,B("#3A3835"),2);Rect(1322,y+94,110*fills[i]/100,7,Gold,2);
            Text(trophies[i],22,1450,y+62,260,White);
        }
        Text("LB / RB Platforms     Ⓧ Sort Order     Ⓨ Show     Ⓐ Select     Ⓑ Back",19,1124,1040,780,White);
    }
    // Centered line of text
    void CenterText(string text,double size,double cx,double y,Brush? brush=null,bool bold=false,bool light=false)
    {
        var f=new FormattedText(CreatorPreviewText.Get(text),CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            new Typeface(AnikiVisualPackCreator.Infrastructure.UiFont.Family,FontStyles.Normal,bold?FontWeights.SemiBold:light?FontWeights.Light:FontWeights.Normal,FontStretches.Normal),
            size,brush??White,1);
        dc.DrawText(f,new Point(cx-f.Width/2,y));
    }
    void Notifications()
    {
        // Title on a rule, section menu on the left, notification rows on the right
        var title=new FormattedText(L("Notifications","Notifications"),CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            new Typeface(AnikiVisualPackCreator.Infrastructure.UiFont.Family,FontStyles.Normal,FontWeights.Light,FontStretches.Normal),58,White,1);
        dc.DrawText(title,new Point(106,40));Rule(0,135,1920);
        void Menu(string label,double y,string count="",bool selected=false,bool focus=false){
            if(focus)Rect(140,y,400,62,B("#2F2D2A"),6,White,2);
            Text(label,22,206,y+16,260,selected?White:Muted);Text(count,18,505,y+19,40,selected?White:Muted);
            dc.DrawEllipse(null,new Pen(selected?White:Muted,1.5),new Point(172,y+31),9,9);
        }
        Menu(L("Tout","All"),171,"3",true,true);Rule(156,245,368);
        Menu("Playnite",261,"1");Menu("Aniki",327,"2");Menu("Steam",393);Rule(156,467,368);
        Menu(L("Téléchargements","Downloads"),483,"1");Menu(L("Mises à jour","Updates"),549,"2");
        Text(L("Aujourd’hui","Today"),16,628,171,400,Muted,true);
        string[] titles={"Yakuza 0","The Witcher 3: Wild Hunt","Sifu"};int[] games={Yakuza0,Witcher3,Sifu};
        string[] lines={L("Nouveau succès débloqué : Un nouveau départ","New achievement unlocked: A new beginning"),
            L("Une mise à jour est disponible pour ce jeu.","An update is available for this game."),
            L("Votre ami joue maintenant à ce jeu.","Your friend is now playing this game.")};
        for(int i=0;i<3;i++){
            var y=203+i*118;Rect(626,y,1154,108,Card,6,i==0?White:Line,i==0?3:2);Cover(629,y+3,102,102,games[i],3);
            Text(titles[i],26,756,y+18,820);Text(lines[i],19,756,y+60,820,Muted);
            Text("15:2"+i,16,1700,y+18,70,Muted);if(i<2)dc.DrawEllipse(Gold,null,new Point(1757,y+56),5,5);
        }
        Footer(L("Ⓧ Tout marquer comme lu     Ⓨ Options     Ⓑ Retour     Ⓐ Choisir",
            "Ⓧ Mark all as read     Ⓨ Options     Ⓑ Back     Ⓐ Select"));
    }
    void Download()
    {
        // Centered console download: ring with icon, task, bar, count and percent, then the add-ons
        dc.DrawEllipse(null,new Pen(B("#2C2A28"),4),new Point(960,245),73,73);
        dc.DrawGeometry(null,new Pen(Gold,4){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},
            Geometry.Parse("M 960,172 A 73,73 0 0 1 1029.4,222.4"));
        dc.DrawEllipse(B("#262422"),null,new Point(960,245),59,59);
        var arrow=new Pen(Gold,3){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        dc.DrawLine(arrow,new Point(958,220),new Point(958,266));
        dc.DrawLine(arrow,new Point(943,252),new Point(958,267));dc.DrawLine(arrow,new Point(973,252),new Point(958,267));
        dc.DrawLine(arrow,new Point(941,273),new Point(975,273));
        CenterText(L("Téléchargement de Yakuza 0…","Downloading Yakuza 0…"),36,960,362,White,true);
        Rect(470,445,980,10,B("#171614"),5);Rect(470,445,196,10,Gold,5);
        Text("1 / 5",22,469,476,200,White,true);Text("20%",30,1385,470,100,Gold,true);
        string[] items={"Yakuza 0","Yakuza Kiwami","007: Everything or Nothing","Marvel Tōkon: Fighting Souls","Persona 5"};
        for(int i=0;i<5;i++){
            var y=538+i*52;var current=i==1;
            if(current){Rect(470,y,980,52,B("#171614"),0);Rect(470,y,3,52,Gold,0);}
            Text((i+1).ToString(),18,489,y+14,40,current?White:Muted);Text(items[i],20,534,y+13,700,i==0?Muted:current?White:Muted,current);
            if(i==0)Text("✓",18,1410,y+12,30,Gold);if(current)dc.DrawEllipse(Gold,null,new Point(1418,y+26),5,5);
            Rule(470,y+51,980);
        }
        Footer(L("Ⓑ Annuler","Ⓑ Cancel"));
    }
    void WebBrowser()
    {
        // Browser home: title and clock, search field, round favorites, recent pages
        Text("A N I K I",11,62,28,200,Muted,true);Text(L("NAVIGATEUR WEB","WEB BROWSER"),30,60,40,600,White,true);Text("16:06",22,1806,40,90,White,true);
        Rect(581,111,758,58,B("#22201E"),29,Line,2);
        dc.DrawEllipse(null,new Pen(White,2),new Point(619,138),8,8);dc.DrawLine(new Pen(White,2),new Point(613,144),new Point(608,149));
        Text(L("Rechercher ou saisir une adresse","Search or type an address"),20,647,128,600);
        Rect(60,332,4,24,White,2);Text(L("Favoris","Favorites"),24,76,328,400,White,true);
        string[] names={"JV.com","Reddit","YouTube","Netflix","Crunchyroll","Twitch"};
        string[] colors={"#1B2633","#FF4500","#FF0000","#F2F2F2","#F47521","#6441A5"};
        for(int i=0;i<6;i++){
            var x=412+i*214;
            if(i==0)dc.DrawEllipse(null,new Pen(Gold,4),new Point(x,451),88,88);
            dc.DrawEllipse(B(colors[i]),null,new Point(x,451),74,74);
            CenterText(names[i],18,x,544,White,true);
        }
        Rect(60,651,4,24,White,2);Text(L("Récents","Recent"),24,76,647,400,White,true);
        string[] recent={"Playnite","YouTube","Crunchyroll"};
        for(int i=0;i<5;i++){
            var x=82+i*385;
            if(i<3){Art(x,744,368,207,i,4);Rect(x,880,368,71,new LinearGradientBrush(Color.FromArgb(0,0,0,0),Color.FromArgb(220,0,0,0),90),0);Text(recent[i],18,x+12,918,340,White,true);}
            else Rect(x,744,368,207,B(i==3?"#1A7A5C":"#1F64B4"),4);
        }
        Footer(L("Ⓐ Choisir     ☰ Entrée     ⧉ Fermer la page     Ⓧ Clavier","Ⓐ Select     ☰ Enter     ⧉ Close web view     Ⓧ Keyboard"));
    }
    void GameOptions()
    {
        // Game options: dark wash to the right, the game on the left, tiles then option rows
        Rect(0,0,1920,1080,new LinearGradientBrush(Color.FromArgb(102,0,0,0),Color.FromArgb(166,0,0,0),0),0);
        Cover(90,247,430,430,Yakuza0,4);
        Text("Yakuza 0",34,90,703,520,White,true);Text("Steam  ·  "+L("Installé","Installed")+"  ·  23,1 h",17,90,752,520,Muted);
        Rect(90,790,58,30,null,8,Gold,1.5);Text("HDR",14,103,796,50,Gold,true);
        Text("O P T I O N S",15,634,62,400,Muted);
        string[] tiles={L("Jouer","Play"),L("Ajouter aux favoris","Add to Favorites"),L("Masquer ce jeu","Hide this game")};
        string[] icons={"▷","☆","⊘"};
        for(int i=0;i<3;i++){var x=631+i*400;Rect(x,96,384,138,Card,8,i==0?White:Line,i==0?3:2);Text(icons[i],30,x+22,108,60);Text(tiles[i],21,x+23,186,330,White,true);}
        void Row(string label,double y,bool more=true,bool on=false){
            Rect(633,y,1182,58,Card,6,Line,2);Text(label,20,700,y+16,900);
            dc.DrawEllipse(null,new Pen(Muted,1.5),new Point(669,y+29),10,10);
            if(on){Rect(1750,y+17,46,25,Gold,8);Text("ON",13,1762,y+21,40,B("#22201E"),true);}
            else if(more)Text("›",24,1780,y+10,30,Muted);
        }
        Text(L("Bibliothèque","Library"),16,636,262,400,Muted);
        Row(L("HDR système","System HDR"),293,on:true);Row(L("Modifier les champs","Edit fields"),361);Row(L("Personnaliser les images","Customize images"),429,false);
        Row(L("Carte musicale","Music card"),497,false);Row(L("Extensions","Extensions"),565);
        Text("Aniki",16,636,652,400,Muted);
        Row(L("Liens du jeu","Game Links"),683);Row(L("Explorer","Explore"),751);Row(L("Galerie média","Media Gallery"),819);Row(L("Souvenirs de succès","Achievements Memories"),887);
        Footer(L("Ⓑ Retour     Ⓐ Choisir","Ⓑ Back     Ⓐ Select"));
    }
    // Quick access menu and dialog, drawn over the pack's image in the pixels of the exported asset
    internal static void DrawMenuContent(DrawingContext context,string fileName,int width,int height)
    {
        var scene=new CurrentVisualPackPreview(context,null);
        var menu=fileName=="MainMenu.jpg";
        context.PushTransform(new ScaleTransform(width/(menu?531.0:830.0),height/(menu?986.0:429.0)));
        if(menu)scene.QuickAccessMenu();else scene.Dialog();
        context.Pop();
    }
    // Centred translated text, reduced when a language needs more room
    void Fit(string text,double size,double cx,double cy,double max,Brush? brush=null,bool bold=true)
    {
        var width=Measure(text,size,bold);if(width>max){size*=max/width;width=max;}
        Text(text,size,cx-width/2,cy-size*.67,max+4,brush,bold);
    }
    void QuickAccessMenu()
    {
        Avatar(51,58,27);Text("Player",22,92,42,205,White,true);
        Icon("\uE8B1",22,325,58);Icon("\uE895",22,373,58);
        Rect(402,42,106,32,B("#10332C"),16,B("#1F6B50"),1.2);
        var online=Math.Min(70,Measure("Online",13,true));dc.DrawEllipse(B("#4BD37B"),null,new Point(455-online/2-4,58),4,4);Fit("Online",13,461,58,70);
        Rect(18,109,121,41,Gold,13);
        string[] tabs={"Home","Activity","Audio","Settings"};double[] tx={78.5,203,327,452};
        for(int i=0;i<4;i++)Fit(tabs[i],17,tx[i],130,112,i==0?B("#22201E"):White);
        Rule(22,156,486);
        Rect(20,169,158,67,B("#2C2A28"),14,Gold,2);
        string[] tiles={"Lock screen","Switch profile","Power"};string[] glyphs={"\uE72E","\uE779","\uE7E8"};double[] cx={99,265,432};
        for(int i=0;i<3;i++){Icon(glyphs[i],21,cx[i],190);Fit(tiles[i],15,cx[i],215,148);}
        Text("Quick access",20,20,244,480,B("#D9BE8A"),true);
        string[] rows={"Profile","Achievements","Notification Center","Explore Page","Aniki Media Center","Capture Gallery","Aniki Web Browser","Theme Shop","Extension Suite","Help and Support"};
        string[] icons={"\uE77B","","\uEA8F","","\uE714","\uE8B9","\uE774","\uE719","\uEA86","\uE897"};
        for(int i=0;i<rows.Length;i++){
            var y=305+i*62+(i>2?12:0);
            if(i==1)Center("🏆",21,59,y);
            else if(i==3){
                // Compass
                dc.DrawEllipse(null,new Pen(White,1.8),new Point(59,y),11.5,11.5);
                dc.PushTransform(new RotateTransform(45,59,y));
                var needle=new StreamGeometry();using(var g=needle.Open()){g.BeginFigure(new Point(59,y-7.5),true,true);g.LineTo(new Point(62.5,y),true,false);g.LineTo(new Point(59,y+7.5),true,false);g.LineTo(new Point(55.5,y),true,false);}
                dc.DrawGeometry(White,null,needle);dc.Pop();
            }
            else Icon(icons[i],22,59,y);
            Text(rows[i],20,102,y-14,400,White,true);
        }
        Rule(28,468,474);Rule(22,931,486);
        Text("Menu",13,22,950,150,White,true);
        var back=Math.Min(150,Measure("Back",18));Text("Back",18,488-back,946,back+4);
        dc.DrawEllipse(White,null,new Point(462-back,959),15,15);Center("B",16,462-back,959,B("#22201E"),true);
    }
    void Dialog()
    {
        Fit("Restart Playnite?",28,415,46,760,B("#D9BE8A"));
        var message=new FormattedText(CreatorPreviewText.Get("Playnite needs to be restarted in order to apply new settings. Restart now?"),CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            AnikiVisualPackCreator.Infrastructure.UiFont.Regular,21,White,1){MaxTextWidth=770,MaxTextHeight=200,Trimming=TextTrimming.WordEllipsis};
        dc.DrawText(message,new Point(31,86));
        Rect(37,300,170,54,B("#2C2A28"),15,Gold,2);Fit("Yes",21,122,327,150);Fit("No",21,302,327,150);
    }
    // Same opacity, fades and shade as the theme view that shows this image
    static void DrawBackground(DrawingContext dc,BitmapSource image,string fileName,Rect bounds)
    {
        var opacity=fileName switch{
            "MainBackground.jpg"=>1.0,"StoreView.jpg"=>.85,"GameOptionsView.jpg"=>.35,"Welcome.jpg" or "DownloadView.jpg"=>.30,"MediaView.jpg"=>.20,
            "FriendsView.jpg" or "NotificationView.jpg" or "StatView.jpg"=>.14,"FrameSettingsBackground.jpg"=>.10,_=>.15};
        LinearGradientBrush Vertical(params (byte Alpha,double Offset)[] stops)
        {
            var brush=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
            foreach(var stop in stops)brush.GradientStops.Add(new GradientStop(Color.FromArgb(stop.Alpha,0,0,0),stop.Offset));
            return brush;
        }
        var mask=fileName switch{
            "Welcome.jpg"=>Vertical((255,0),(255,.9),(0,1)),
            "MediaView.jpg"=>Vertical((255,0),(128,.3),(128,.6),(255,1)),
            "FriendsView.jpg" or "NotificationView.jpg" or "StatView.jpg" or "DownloadView.jpg"=>Vertical((0,0),(255,.1),(255,.9),(0,1)),
            _=>null};
        dc.PushOpacity(opacity);
        if(mask!=null)dc.PushOpacityMask(mask);
        dc.DrawImage(image,bounds);
        if(mask!=null)dc.Pop();
        dc.Pop();
        if(fileName=="StoreView.jpg")dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(161,12,11,10)),null,bounds);
        if(fileName=="WebBrowserView.jpg")dc.DrawRectangle(Vertical((90,0),(40,.4),(200,1)),null,bounds);
    }
    internal static BitmapSource Render(BitmapSource? background,string fileName,int width,int height,BitmapSource? homeProfileCard=null)
    {
        var visual=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.Fant);
        using(var dc=visual.RenderOpen()){
            dc.PushTransform(new ScaleTransform(width/1920.0,height/1080.0));
            var bounds=new Rect(0,0,1920,1080);dc.PushClip(new RectangleGeometry(bounds));
            var baseBrush=new RadialGradientBrush(Color.FromRgb(37,36,36),Color.FromRgb(23,21,20));
            dc.DrawRectangle(baseBrush,null,bounds);
            if(background!=null)DrawBackground(dc,background,fileName,bounds);
            var scene=new CurrentVisualPackPreview(dc,homeProfileCard);
            switch(fileName){case "FrameSettingsBackground.jpg":scene.Settings();break;case "StatView.jpg":scene.Profile();break;case "StoreView.jpg":scene.Store();break;case "FriendsView.jpg":scene.Friends();break;case "NotificationView.jpg":scene.Notifications();break;case "DownloadView.jpg":scene.Download();break;case "WebBrowserView.jpg":scene.WebBrowser();break;case "Welcome.jpg":scene.Home();break;case "AchievementsView.jpg":scene.Achievements();break;case "MainBackground.jpg":scene.MyGames();break;case "MediaView.jpg":scene.Captures();break;case "GameOptionsView.jpg":scene.GameOptions();break;default:throw new ArgumentException(nameof(fileName));}
            dc.Pop();dc.Pop();
        }
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);bitmap.Freeze();return bitmap;
    }
}



