using RadioButton=System.Windows.Controls.RadioButton;
using System.Windows;
using System.Windows.Controls;
using Loc=AnikiVisualPackCreator.Localization.LocalizationService;
namespace AnikiVisualPackCreator;
public partial class ColorPackWindow
{
    readonly Dictionary<string,RadioButton> currentSceneTabs=new();
    readonly Dictionary<string,FrameworkElement> currentSceneViews=new();
    readonly bool detailedPreviews;
    // "Panneaux" shows the main menu (the top bar shortcuts panel left the theme)
    static readonly string[] simpleSceneIds={"Mes jeux","Mes jeux bandeau","Accueil","Panneaux","Social","Messages","Fiche de jeu"};
    string currentScene="";
    void InstallCurrentColorScenes()
    {
        var tabs=(WrapPanel)PreviewMainTab.Parent;
        currentSceneTabs[detailedPreviews?"Bibliothèque":"Mes jeux"]=PreviewMainTab;currentSceneTabs["Accueil"]=PreviewHubTab;
        currentSceneTabs["Panneaux"]=PreviewMenusTab;currentSceneTabs["Social"]=PreviewSocialTab;currentSceneTabs["Fiche de jeu"]=PreviewDetailsTab;
        var content=(Grid)((Viewbox)PreviewResourceHost.Child).Child;
        content.Children.Clear();
        var ids=detailedPreviews?CurrentColorPreviewScenes.Ids:simpleSceneIds;
        foreach(var id in ids)
        {
            if(!currentSceneTabs.TryGetValue(id,out var radio))
            {
                radio=new RadioButton{GroupName="ColorPreviewScene",Style=(Style)FindResource("PreviewSceneTab")};
                currentSceneTabs[id]=radio;
            }
            radio.Content=!detailedPreviews&&id=="Social"?Loc.Get("ExpertSocial"):CurrentColorPreviewScenes.Label(id);
            radio.Checked+=(_,_)=>ShowCurrentColorScene(id);
            var view=CurrentColorPreviewScenes.Create(id,simplified:!detailedPreviews);view.Visibility=Visibility.Collapsed;
            currentSceneViews[id]=view;content.Children.Add(view);
        }
        tabs.Children.Clear();
        foreach(var id in ids)tabs.Children.Add(currentSceneTabs[id]);
        PreviewCinematicOverlay.Visibility=Visibility.Collapsed;
        ShowCurrentColorScene("Mes jeux");
    }
    internal void ShowCurrentColorScene(string id)
    {
        // Active buttons are shown on the game details buttons now
        if(id=="Raccourcis")id="Fiche de jeu";
        if(!detailedPreviews)id=id switch{
            "Réglages"=>"Panneaux",
            "Amis" or "Vocal" or "Serveurs"=>"Social",
            "Profil" or "Store" or "Packs"=>"Accueil",
            "Bibliothèque"=>"Mes jeux",_=>id};
        if(!currentSceneViews.ContainsKey(id)||currentScene==id)return;
        currentScene=id;
        foreach(var pair in currentSceneViews)pair.Value.Visibility=pair.Key==id?Visibility.Visible:Visibility.Collapsed;
        currentSceneTabs[id].IsChecked=true;
    }
    internal static string ResourceUsage(string resource)=>Loc.Get(resource switch
    {
        "TopBar"=>"ExpertUsageTopBar",
        "BottomBar"=>"ExpertUsageBottomBar",
        "GameListFrameBackgroundBrush"=>"ExpertUsageMainListBackground",
        "SecondaryViewBackground"=>"ExpertUsageSecondaryViewBackground",
        "BackgroundMenu"=>"ExpertUsageBackgroundMenu",
        "OverlayMenu_Mid"=>"ExpertUsageOverlayMenu_Mid",
        "AnikiPillBackgroundBrush"=>"ExpertUsagePillBackground",
        "AnikiPillTextBrush"=>"ExpertUsagePillText",
        "MenuBorderBrush"=>"ExpertUsageMenuBorderBrush",
        "ButtonPlayColor"=>"ExpertUsageButtonPlayColor",
        "ButtonDetailsColor"=>"ExpertUsageButtonDetailsColor",
        "FocusGameBorderBrush"=>"ExpertUsageFocusGameBorderBrush",
        "AnimatedFocusGameBorderBrush"=>"ExpertUsageAnimatedFocusGameBorderBrush",
        "CoverFlash_Core"=>"ExpertUsageCardLight",
        "ButtonBackgroundFocus"=>"ExpertUsageButtonBackgroundFocus",
        "BadgeBackgroundBrush"=>"ExpertUsageBadgeBackgroundBrush",
        "ActiveButtonBackgroundBrush"=>"ExpertUsageActiveButtonBackgroundBrush",
        "ActiveButtonForegroundBrush" => "ExpertUsageActiveButtonForeground",
        "OutgoingMessageBackgroundBrush"=>"ExpertUsageOutgoingMessageBackgroundBrush",
        "TextBrush"=>"ExpertUsageTextBrush",
        "TextAltBrush"=>"ExpertUsageTextAltBrush",
        "TextDetailBrush"=>"ExpertUsageTextDetailBrush",
        "TextHighlightBrush"=>"ExpertUsageTextHighlightBrush",
        "ProgressBrush"=>"ExpertUsageProgressBrush",
        "ProgressBackgroundBrush"=>"ExpertUsageProgressBackgroundBrush",
        "HubCardBorderBrush"=>"ExpertUsageHubCardBorderBrush",
        "HubSuggestedGameBannerBackgroundBrush"=>"ExpertUsageHubSuggestedGameBannerBackgroundBrush",
        "HubAchievementsBackgroundBrush"=>"ExpertUsageHubAchievementsBackgroundBrush",



        "NotificationBackgroundBrush"=>"ExpertUsageNotificationBackgroundBrush",
        "NotificationBorder"=>"ExpertUsageNotificationBorder",
        "CinematicOverlayTintBrush"=>"ExpertUsageCinematicOverlayTintBrush",
        "ShadeBackground"=>"ExpertUsageShadeBackground",
        "ShadeBackgroundDetails"=>"ExpertUsageShadeBackgroundDetails",
        "ShadeBottom"=>"ExpertUsageShadeBottom",
        "GlassMainBrush"=>"ExpertUsageGlassMainBrush",
        "SocialVoiceVolumeBrush"=>"ExpertUsageSocialVoiceVolumeBrush",
        "SocialVoiceBorderBrush"=>"ExpertUsageSocialVoiceBorderBrush",
        "PageDotsBackgroundBrush"=>"ExpertUsagePageDotsBackgroundBrush",
        "PageDotsFocusBrush"=>"ExpertUsagePageDotsFocusBrush",
        "AccentBrush"=>"ExpertUsageAccentBrush",
        "HeaderMenu" or "HubBannerBorderBrush" or "SuccessMainCardBackground" or "ButtonBackgroundNoFocus" or "CardNewsBackgroundBrush" or "CardNewsBorderBrush"=>"SceneUsageLegacy",
        _=>"SceneUsageShared"
    });
}
