using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace StandaloneAssRocket {
static partial class UiTheme {
    public static bool IsDark{get;private set;}
    public static void UseDark(bool dark){IsDark=dark;}
    static Color Tone(int r,int g,int b,int dr,int dg,int db){return IsDark?Color.FromArgb(dr,dg,db):Color.FromArgb(r,g,b);}
    public static Color Accent{get{return Tone(32,89,230,47,106,240);}}
    public static Color AccentDeep{get{return Tone(26,72,189,156,187,255);}}
    public static Color AccentSoft{get{return Tone(234,241,255,26,43,78);}}
    public static Color AccentSoftHover{get{return Tone(217,230,255,32,54,100);}}
    public static Color AccentSoftPressed{get{return Tone(201,221,255,40,68,126);}}
    public static Color AccentLine{get{return Tone(185,208,250,55,83,136);}}
    public static Color PrimaryHover{get{return Tone(24,73,197,74,127,247);}}
    public static Color PrimaryActive{get{return Tone(20,62,174,37,91,214);}}
    public static Color Surface{get{return Tone(255,255,255,17,27,46);}}
    public static Color Background{get{return Tone(236,240,247,10,17,32);}}
    public static Color Ink{get{return Tone(16,28,52,232,239,251);}}
    public static Color Body{get{return Tone(43,58,85,197,210,230);}}
    public static Color Muted{get{return Tone(99,113,138,146,162,189);}}
    public static Color Faint{get{return Tone(138,150,170,111,129,160);}}
    public static Color Line{get{return Tone(226,232,241,33,48,73);}}
    public static Color ControlLine{get{return Tone(205,215,229,50,69,97);}}
    public static Color ControlHover{get{return Tone(178,195,219,74,98,132);}}
    public static Color LineSoft{get{return Tone(237,241,247,27,41,64);}}
    public static Color Input{get{return Tone(255,255,255,17,27,46);}}
    public static Color InputDisabled{get{return Tone(241,244,249,19,30,49);}}
    public static Color InputFocus{get{return Tone(255,255,255,22,35,58);}}
    public static Color Success{get{return Tone(22,129,90,76,200,148);}}
    public static Color SuccessSoft{get{return Tone(228,245,237,24,55,48);}}
    public static Color Danger{get{return Tone(197,54,54,255,128,128);}}
    public static Color DangerSoft{get{return Tone(253,235,234,56,35,46);}}
    public static Color DangerLine{get{return Tone(240,185,185,136,65,79);}}
    public static Color Warning{get{return Tone(156,93,9,226,164,76);}}
    public static Color WarningSoft{get{return Tone(253,241,219,52,44,34);}}
    public static Color WarningLine{get{return Tone(242,220,175,114,86,48);}}
    public static Color Hover{get{return Tone(237,242,249,28,43,69);}}
    public static Color DisabledBorder{get{return Tone(226,233,243,44,58,80);}}
    public static Color CheckDisabled{get{return Tone(191,204,224,55,70,94);}}
    public static Color CheckBorder{get{return Tone(205,215,229,50,69,97);}}
    public static Color PillFill{get{return Tone(246,248,252,22,35,58);}}
    public static Color PillLine{get{return Tone(228,234,243,38,55,82);}}
    public static Color SecondaryInk{get{return Tone(104,119,140,157,175,201);}}
    public static Color SecondaryBar{get{return Tone(198,210,228,69,85,111);}}
    public static Color LogBackground{get{return Tone(248,250,254,18,24,34);}}
    public static Color LogText{get{return Tone(57,71,92,174,192,217);}}
    public static Color ScrollThumb{get{return Tone(187,201,222,67,84,110);}}
    public static Color ScrollHover{get{return Tone(150,172,204,102,127,164);}}
    public static Color ProgressTrack{get{return Tone(230,236,245,35,46,64);}}
    public static Color RowSelected{get{return Tone(232,240,255,30,48,80);}}
    public static Color RowHover{get{return Tone(250,252,255,31,42,58);}}
    public static Color CaptionHover{get{return Tone(229,235,245,42,54,74);}}
    public static Color WaitFore{get{return Tone(112,128,150,160,177,201);}}
    public static Color WaitBack{get{return Tone(242,245,250,37,48,66);}}
    public static Color Divider{get{return Tone(219,226,238,50,64,85);}}
}

sealed partial class MainForm {
    const string GitHubUrl="https://github.com/Enfana5780/SupCraft";
    ActionButton themeButton,githubButton;
    internal bool IsDarkMode{get{return UiTheme.IsDark;}}
    int HeaderInteractiveLeft{get{return githubButton!=null?githubButton.Left:themeButton==null?minimizeButton.Left:themeButton.Left;}}
    void ConfigureAppearance(){
        githubButton=UiButton("GitHub",OpenGitHub,false);githubButton.Icon=UiIcon.GitHub;githubButton.IconOnly=true;githubButton.AccessibleName="打开 SupCraft GitHub 仓库";headerPanel.Controls.Add(githubButton);
        themeButton=UiButton("深色模式",()=>SetDarkMode(!IsDarkMode),false);themeButton.IconOnly=true;themeButton.AccessibleName="切换深色模式";themeButton.AccessibleDescription="切换程序的浅色和深色外观";headerPanel.Controls.Add(themeButton);
        foreach(var button in new[]{githubButton,themeButton})button.BackColor=UiTheme.Background;
        tips.SetToolTip(githubButton,"在系统浏览器中打开 SupCraft 的 GitHub 仓库");
        UpdateThemeButton();
    }
    void UpdateThemeButton(){
        if(themeButton==null)return;
        themeButton.Text=IsDarkMode?"浅色模式":"深色模式";themeButton.Icon=IsDarkMode?UiIcon.Sun:UiIcon.Moon;
        themeButton.AccessibleName=IsDarkMode?"切换浅色模式":"切换深色模式";
        tips.SetToolTip(themeButton,IsDarkMode?"当前为深色模式，点击切换到浅色模式":"当前为浅色模式，点击切换到深色模式");
        themeButton.Invalidate();if(githubButton!=null)githubButton.Invalidate();
    }
    void OpenGitHub(){
        try{Process.Start(new ProcessStartInfo{FileName=GitHubUrl,UseShellExecute=true});}
        catch(Exception ex){
            MessageBox.Show(this,"无法使用系统浏览器打开 GitHub 页面。\r\n请检查默认浏览器设置，或手动访问：\r\n"+GitHubUrl+"\r\n\r\n"+ex.Message,"无法打开 GitHub",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }
    internal void SetDarkMode(bool dark){
        if(UiTheme.IsDark==dark){UpdateThemeButton();return;}
        var controls=Descendants(this).ToArray();
        foreach(var select in controls.OfType<UiSelect>())if(select.Popup!=null)select.Popup.Close();
        var properties=typeof(UiTheme).GetProperties(BindingFlags.Public|BindingFlags.Static).Where(p=>p.PropertyType==typeof(Color)).ToArray();
        var oldPalette=properties.Select(p=>(Color)p.GetValue(null,null)).ToArray();
        var backgrounds=controls.Select(c=>c.BackColor.ToArgb()).ToArray();var foregrounds=controls.Select(c=>c.ForeColor.ToArgb()).ToArray();
        SuspendLayout();queue.BeginUpdate();
        try{
            UiTheme.UseDark(dark);var colors=new Dictionary<int,Color>();
            for(int i=0;i<properties.Length;i++)if(!colors.ContainsKey(oldPalette[i].ToArgb()))colors.Add(oldPalette[i].ToArgb(),(Color)properties[i].GetValue(null,null));
            colors[oldPalette[Array.FindIndex(properties,p=>p.Name=="Surface")].ToArgb()]=UiTheme.Surface;
            for(int i=0;i<controls.Length;i++){Color color;if(colors.TryGetValue(backgrounds[i],out color))controls[i].BackColor=color;if(colors.TryGetValue(foregrounds[i],out color))controls[i].ForeColor=color;}
            BackColor=headerPanel.BackColor=UiTheme.Background;
            statusPanel.BackColor=status.BackColor=elapsedLabel.BackColor=progress.BackColor=UiTheme.Surface;
            foreach(Control c in headerPanel.Controls)c.BackColor=c.Name=="brandDivider"?UiTheme.Divider:UiTheme.Background;
            foreach(var card in new[]{filesCard,settingsCard,logsCard})card.BackColor=UiTheme.Background;
            queue.BackColor=UiTheme.Surface;queue.ForeColor=UiTheme.Ink;
            queueFrame.BackColor=queueFrame.FillColor=UiTheme.Surface;queueFrame.BorderColor=UiTheme.ControlLine;queueFrame.Invalidate();
            log.BackColor=UiTheme.LogBackground;log.ForeColor=UiTheme.LogText;
            logWell.FillColor=UiTheme.LogBackground;logWell.BorderColor=UiTheme.LineSoft;
            foreach(Control c in logWell.Controls)if(c!=log)c.BackColor=UiTheme.LogBackground;
            foreach(var shell in controls.OfType<InputShell>())shell.RefreshAppearance();
            foreach(var frame in new[]{previewFilesFrame,previewRowsFrame}){
                frame.BackColor=frame.FillColor=UiTheme.Surface;
                frame.BorderColor=UiTheme.ControlLine;frame.Invalidate();
            }
            previewHeader.BackColor=UiTheme.LogBackground;
            previewPagerLine.BackColor=UiTheme.Divider;
            previewList.RefreshTheme();
            UpdateThemeButton();UpdateChromeTheme();
        }finally{queue.EndUpdate();ResumeLayout(false);Invalidate(true);Refresh();}
    }
}
}
