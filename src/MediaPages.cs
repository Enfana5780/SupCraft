using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using SupCraft.Media;

namespace StandaloneAssRocket {
sealed class MediaTabButton:Button {
    int P(int value){return UiTheme.Pixels(this,value);}
    public bool Selected;public UiIcon Icon;public Action<Keys> Navigate;
    bool hover;Font boldFont,boldSource;
    public MediaTabButton(string text){
        Text=text;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;BackColor=UiTheme.Background;Cursor=Cursors.Hand;Font=UiTheme.NavFont;TabStop=true;AccessibleRole=AccessibleRole.PageTab;
    }
    Font BoldFont(){
        if(boldSource!=Font){if(boldFont!=null)boldFont.Dispose();boldFont=new Font(Font,FontStyle.Bold);boldSource=Font;}
        return boldFont;
    }
    public int PreferredWidth(){return TextRenderer.MeasureText(Text,BoldFont()).Width+P(24)+(Icon!=UiIcon.None?P(24):0);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        var rect=new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
        if(Selected)UiTheme.Fill(g,rect,P(8),UiTheme.AccentSoft);else if(hover)UiTheme.Fill(g,rect,P(8),UiTheme.Hover);
        Color fore=!Enabled?UiTheme.Faint:Selected?UiTheme.AccentDeep:hover?UiTheme.Ink:UiTheme.Muted;
        UiTheme.DrawCaption(g,this,Text,Selected?BoldFont():Font,fore,Icon,P(17),P(7));
        if(Focused&&ShowFocusCues&&Enabled)using(var pen=new Pen(UiTheme.Accent,1.8f))using(var path=UiTheme.Round(Rectangle.Inflate(rect,-P(2),-P(2)),P(6)))g.DrawPath(pen,path);
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnFontChanged(EventArgs e){base.OnFontChanged(e);Invalidate();}
    protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
    protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
    protected override void OnEnabledChanged(EventArgs e){Invalidate();base.OnEnabledChanged(e);}
    protected override bool IsInputKey(Keys keyData){return keyData==Keys.Left||keyData==Keys.Right||keyData==Keys.Home||keyData==Keys.End||base.IsInputKey(keyData);}
    protected override void OnKeyDown(KeyEventArgs e){
        if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right||e.KeyCode==Keys.Home||e.KeyCode==Keys.End){var navigate=Navigate;if(navigate!=null)navigate(e.KeyCode);e.Handled=true;}
        base.OnKeyDown(e);
    }
    protected override void Dispose(bool disposing){if(disposing&&boldFont!=null){boldFont.Dispose();boldFont=null;}base.Dispose(disposing);}
}

sealed class MediaTabs:Control {
    int P(int value){return UiTheme.Pixels(this,value);}
    readonly MediaTabButton[] tabs;int selectedIndex;
    public MediaTabs(string[] items):this(items,null){}
    public MediaTabs(string[] items,UiIcon[] icons){
        BackColor=UiTheme.Background;Font=UiTheme.NavFont;AccessibleName="页面切换";AccessibleDescription="切换转换工作台、SUP 预览和 MKV 封装";
        tabs=new MediaTabButton[items.Length];
        for(int i=0;i<items.Length;i++){
            int index=i;var tab=new MediaTabButton(items[i]);if(icons!=null&&i<icons.Length)tab.Icon=icons[i];
            tab.Navigate=key=>{int target=key==Keys.Left?Math.Max(0,index-1):key==Keys.Right?Math.Min(tabs.Length-1,index+1):key==Keys.Home?0:tabs.Length-1;Select(target,true);};
            tab.Click+=(s,e)=>Select(index,true);tabs[i]=tab;Controls.Add(tab);
        }
        if(tabs.Length>0)tabs[0].Selected=true;
    }
    public int SelectedIndex{
        get{return selectedIndex;}
        set{int index=Math.Max(0,Math.Min(tabs.Length-1,value));if(index==selectedIndex)return;Select(index,false);}
    }
    public event EventHandler SelectedIndexChanged;
    void Select(int index,bool focus){
        if(index<0||index>=tabs.Length)return;
        if(focus)tabs[index].Focus();
        if(index==selectedIndex)return;
        selectedIndex=index;for(int i=0;i<tabs.Length;i++){tabs[i].Selected=i==index;tabs[i].Invalidate();}
        var handler=SelectedIndexChanged;if(handler!=null)handler(this,EventArgs.Empty);
    }
    public int PreferredWidth(){int width=P(4);for(int i=0;i<tabs.Length;i++)width+=tabs[i].PreferredWidth()+P(4);return width;}
    void LayoutTabs(){
        if(tabs==null)return;foreach(var tab in tabs)if(tab==null)return;
        if(tabs.Length==0)return;
        int x=P(4),gap=P(4),height=Math.Max(1,Height),sum=0;var widths=new int[tabs.Length];
        for(int i=0;i<tabs.Length;i++){widths[i]=tabs[i].PreferredWidth();sum+=widths[i];}
        int available=Math.Max(1,Width-gap*(tabs.Length+1));
        if(sum>available){
            int used=0;
            for(int i=0;i<tabs.Length;i++){widths[i]=Math.Max(P(44),available*widths[i]/sum);used+=widths[i];}
            int extra=used-available;
            for(int i=tabs.Length-1;i>=0&&extra>0;i--){int cut=Math.Min(extra,widths[i]-P(44));widths[i]-=cut;extra-=cut;}
        }
        for(int i=0;i<tabs.Length;i++){tabs[i].SetBounds(x,0,Math.Max(1,widths[i]-1),height);x+=widths[i]+gap;}
    }
    protected override void OnLayout(LayoutEventArgs e){base.OnLayout(e);LayoutTabs();}
}

sealed class PreviewFileEntry {
    public readonly string Path,Name;
    public PreviewFileEntry(string path){Path=path;Name=System.IO.Path.GetFileName(path);}
    public override string ToString(){return Name;}
}

sealed class MediaListBox:ListBox {
    int P(int value){return UiTheme.Pixels(this,value);}
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SetWindowTheme(IntPtr window,string theme,string subId);
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);RefreshTheme();}
    internal void RefreshTheme(){
        if(IsHandleCreated)SetWindowTheme(Handle,UiTheme.IsDark?"DarkMode_Explorer":null,null);
    }
    public MediaListBox(){
        DrawMode=DrawMode.OwnerDrawFixed;BorderStyle=BorderStyle.None;IntegralHeight=false;BackColor=UiTheme.Surface;ForeColor=UiTheme.Ink;Font=UiTheme.TableFont;ItemHeight=30;
        SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);DoubleBuffered=true;
    }
    protected override void OnDrawItem(DrawItemEventArgs e){
        if(e.Index<0||e.Index>=Items.Count)return;
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        bool selected=(e.State&DrawItemState.Selected)==DrawItemState.Selected;
        using(var brush=new SolidBrush(selected?UiTheme.RowSelected:BackColor))g.FillRectangle(brush,e.Bounds);
        if(selected)UiTheme.Fill(g,new Rectangle(e.Bounds.X+P(4),e.Bounds.Y+P(7),P(3),Math.Max(P(4),e.Bounds.Height-P(14))),1,UiTheme.Accent);
        string text=GetItemText(Items[e.Index]??"");
        UiTheme.Text(g,text,Font,new Rectangle(e.Bounds.X+P(14),e.Bounds.Y,Math.Max(P(10),e.Bounds.Width-P(22)),e.Bounds.Height),selected?UiTheme.AccentDeep:UiTheme.Body,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
    }
    protected override void OnMouseMove(MouseEventArgs e){Cursor=IndexFromPoint(e.Location)>=0?Cursors.Hand:Cursors.Default;base.OnMouseMove(e);}
    protected override void OnMouseLeave(EventArgs e){Cursor=Cursors.Default;base.OnMouseLeave(e);}
}

struct PreviewCue { public long StartMs,EndMs;public bool Forced; }

sealed class PreviewLoadResult { public int Width,Height;public PreviewCue[] Cues; }

sealed class MuxScanResult { public string[] Videos,Subtitles;public MuxPair[] Pairs; }

sealed class MuxRow {
    public string Video="",Subtitle="",MatchKind="none";
    public Panel Panel;public UiCheckBox Check;public Label Name;public UiSelect Choice;
}

sealed class PreviewSession {
    readonly object gate=new object(),operation=new object();readonly CancellationTokenSource cts=new CancellationTokenSource();
    PgsDocument doc;int busy;bool closed;
    public CancellationToken Token{get{return cts.Token;}}
    public bool Attach(PgsDocument value){
        lock(gate){
            if(closed)return false;
            bool cancelled;try{cancelled=cts.IsCancellationRequested;}catch(ObjectDisposedException){cancelled=true;}
            if(cancelled)return false;
            doc=value;return true;
        }
    }
    public void Run(Action<PgsDocument> body){
        lock(gate){
            if(closed)throw new OperationCanceledException();
            bool cancelled;try{cancelled=cts.IsCancellationRequested;}catch(ObjectDisposedException){cancelled=true;}
            if(cancelled)throw new OperationCanceledException();
            busy++;
        }
        try{
            lock(operation){
                PgsDocument current;lock(gate)current=doc;
                if(current==null)throw new OperationCanceledException();
                body(current);
            }
        }finally{lock(gate){busy--;if(busy==0)Monitor.PulseAll(gate);}}
    }
    public void Close(){
        lock(gate){if(closed)return;closed=true;}
        try{cts.Cancel();}catch(ObjectDisposedException){}
        Task.Run((Action)(()=>{
            lock(gate){while(busy>0)Monitor.Wait(gate);}
            PgsDocument current=doc;doc=null;
            if(current!=null){try{current.Dispose();}catch{}}
            try{cts.Dispose();}catch{}
        }));
    }
}

sealed class PreviewRow:Control {
    int P(int value){return UiTheme.Pixels(this,value);}
    public int Number;public long StartMs,EndMs;public bool Forced;
    Bitmap image;string error;bool hover;Font boldFont,boldSource;
    public event Action<PreviewRow> Activate;
    public PreviewRow(){
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        BackColor=UiTheme.Surface;Font=UiTheme.TableFont;TabStop=false;
    }
    public Bitmap Image{get{return image;}}
    public void SetCue(int number,long startMs,long endMs,bool forced){
        Number=number;StartMs=startMs;EndMs=endMs;Forced=forced;
        AccessibleName="第 "+number+" 条，" +FormatTime(startMs)+" 至 "+FormatTime(endMs)+(forced?"，强制":"");
    }
    public void SetBitmap(Bitmap bitmap){if(image!=null)image.Dispose();image=bitmap;error=null;Invalidate();}
    public void SetError(string message){if(image!=null){image.Dispose();image=null;}error=String.IsNullOrEmpty(message)?"无法渲染":message;Invalidate();}
    public void ClearImage(){if(image!=null){image.Dispose();image=null;}error=null;Invalidate();}
    Font BoldFont(){if(boldSource!=Font){if(boldFont!=null)boldFont.Dispose();boldFont=new Font(Font,FontStyle.Bold);boldSource=Font;}return boldFont;}
    public void Columns(int width,out int numberX,out int numberWidth,out int timeX,out int timeWidth,out int durationX,out int durationWidth,out int imageX){
        int pad=P(12),gap=P(8);
        numberX=pad;numberWidth=P(56);timeWidth=P(124);durationWidth=P(62);
        int minImage=Math.Min(P(72),Math.Max(P(36),width/6));
        int usable=width-pad-P(10)-gap*3-minImage,natural=numberWidth+timeWidth+durationWidth;
        if(usable<natural&&natural>0){
            double scale=Math.Max(0.45,Math.Min(1.0,(double)usable/natural));
            numberWidth=Math.Max(P(26),(int)Math.Round(numberWidth*scale));
            timeWidth=Math.Max(P(54),(int)Math.Round(timeWidth*scale));
            durationWidth=Math.Max(P(38),(int)Math.Round(durationWidth*scale));
        }
        timeX=numberX+numberWidth+gap;durationX=timeX+timeWidth+gap;imageX=durationX+durationWidth+P(10);
    }
    void DrawTimeLine(Graphics g,int x,int y,int width,int height,string caption,string value){
        int labelWidth=Math.Min(P(15),Math.Max(P(10),width/5));
        UiTheme.Text(g,caption,Font,new Rectangle(x,y,labelWidth,height),UiTheme.Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        UiTheme.Text(g,value,Font,new Rectangle(x+labelWidth,y,Math.Max(0,width-labelWidth),height),UiTheme.Body,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        var card=new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
        bool active=hover&&image!=null;
        UiTheme.Fill(g,card,P(10),active?UiTheme.RowHover:UiTheme.Surface);
        using(var line=new Pen(UiTheme.LineSoft))g.DrawLine(line,P(8),Height-1,Width-P(8),Height-1);
        int numberX,numberWidth,timeX,timeWidth,durationX,durationWidth,imageX;
        Columns(Width,out numberX,out numberWidth,out timeX,out timeWidth,out durationX,out durationWidth,out imageX);
        int lineHeight=P(21),lineGap=P(2),topY=Math.Max(P(2),(Height-(lineHeight*2+lineGap))/2);
        int secondY=topY+lineHeight+lineGap;
        int centerY=Math.Max(P(2),(Height-lineHeight)/2);
        string number="#"+Number.ToString("D4",CultureInfo.InvariantCulture);
        UiTheme.Text(g,number,BoldFont(),new Rectangle(numberX,centerY,numberWidth,lineHeight),UiTheme.Ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        if(Forced){
            int pillHeight=Math.Min(lineHeight,P(18));
            int pillY=Math.Min(Height-P(6)-pillHeight,centerY+lineHeight+P(1));
            var pill=new Rectangle(numberX,pillY,Math.Max(P(20),numberWidth),pillHeight);
            UiTheme.Fill(g,pill,pillHeight/2,UiTheme.AccentSoft);
            UiTheme.Text(g,"强制",Font,new Rectangle(pill.X,pill.Y,pill.Width,pill.Height),UiTheme.AccentDeep,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
        DrawTimeLine(g,timeX,topY,timeWidth,lineHeight,"起",FormatTime(StartMs));
        DrawTimeLine(g,timeX,secondY,timeWidth,lineHeight,"止",FormatTime(EndMs));
        UiTheme.Text(g,FormatDuration(EndMs-StartMs),Font,new Rectangle(durationX,centerY,durationWidth,lineHeight),UiTheme.Body,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        int boxX=Math.Min(imageX,Math.Max(numberX,Width-P(10)-P(40)));
        int boxWidth=Width-P(10)-boxX;
        if(boxWidth<=0)return;
        var box=new Rectangle(boxX,P(5),boxWidth,Math.Max(P(20),Height-P(10)));
        int radius=Math.Min(P(9),Math.Min(box.Width,box.Height)/4);
        var state=g.Save();
        using(var clip=UiTheme.Round(box,radius)){
            g.SetClip(clip,CombineMode.Replace);
            using(var dark=new SolidBrush(Color.FromArgb(13,20,30)))g.FillRectangle(dark,box);
            if(image!=null){
                int padX=Math.Min(P(8),box.Width/4),padY=Math.Min(P(5),box.Height/4);
                var inner=Rectangle.Inflate(box,-padX,-padY);
                if(inner.Width>0&&inner.Height>0&&image.Width>0&&image.Height>0){
                    double scale=Math.Min(1.0,Math.Min((double)inner.Width/image.Width,(double)inner.Height/image.Height));
                    int w=Math.Max(1,Math.Min(inner.Width,(int)Math.Round(image.Width*scale))),h=Math.Max(1,Math.Min(inner.Height,(int)Math.Round(image.Height*scale)));
                    var target=new Rectangle(inner.X+(inner.Width-w)/2,inner.Y+(inner.Height-h)/2,w,h);
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                    g.DrawImage(image,target);
                }
            }else{
                string text=error!=null?"无法渲染":"正在渲染…";
                UiTheme.Text(g,text,Font,new Rectangle(box.X+P(6),box.Y,Math.Max(1,box.Width-P(12)),box.Height),error!=null?Color.FromArgb(255,132,143):Color.FromArgb(154,168,190),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            }
        }
        g.Restore(state);
        UiTheme.Stroke(g,box,radius,active?UiTheme.AccentLine:Color.FromArgb(34,46,64),1f);
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Cursor=Cursors.Default;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseMove(MouseEventArgs e){Cursor=image!=null?Cursors.Hand:Cursors.Default;base.OnMouseMove(e);}
    protected override void OnMouseUp(MouseEventArgs e){
        if(e.Button==MouseButtons.Left&&image!=null){var handler=Activate;if(handler!=null)handler(this);}
        base.OnMouseUp(e);
    }
    public static string FormatTime(long ms){
        if(ms<0)ms=0;long hours=ms/3600000;int minutes=(int)((ms/60000)%60),seconds=(int)((ms/1000)%60),millis=(int)(ms%1000);
        return hours.ToString("00",CultureInfo.InvariantCulture)+":"+minutes.ToString("00",CultureInfo.InvariantCulture)+":"+seconds.ToString("00",CultureInfo.InvariantCulture)+"."+millis.ToString("000",CultureInfo.InvariantCulture);
    }
    public static string FormatDuration(long ms){if(ms<0)ms=0;return (ms/1000.0).ToString("0.000",CultureInfo.InvariantCulture)+" 秒";}
    protected override void Dispose(bool disposing){
        if(disposing){if(image!=null){image.Dispose();image=null;}if(boldFont!=null){boldFont.Dispose();boldFont=null;}}
        base.Dispose(disposing);
    }
}

sealed class PgsViewerForm:Form {
    readonly Bitmap picture;readonly string caption;readonly Font captionFont;readonly float scale;
    public PgsViewerForm(MainForm owner,Bitmap picture,string caption){
        this.picture=picture;this.caption=caption??"";scale=Math.Max(1F,owner.UiScale);captionFont=owner.ScaleFont(UiTheme.SmallFont);
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;BackColor=Color.FromArgb(10,12,17);DoubleBuffered=true;KeyPreview=true;Text="字幕大图";AutoScaleMode=AutoScaleMode.None;Cursor=Cursors.Hand;
        var area=Screen.FromControl(owner).WorkingArea;
        int width=Math.Min(S(1180),Math.Max(S(520),(int)(area.Width*.86))),height=Math.Min(S(760),Math.Max(S(360),(int)(area.Height*.84)));
        ClientSize=new Size(width,height);
    }
    int S(int value){return Math.Max(1,(int)Math.Round(value*scale));}
    protected override void OnShown(EventArgs e){base.OnShown(e);Activate();Focus();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        int top=S(34);var area=new Rectangle(S(12),top,Math.Max(1,ClientSize.Width-S(24)),Math.Max(1,ClientSize.Height-top-S(12)));
        UiTheme.Text(g,caption+"   ·   点击任意位置或按 Esc 关闭",captionFont,new Rectangle(S(14),0,Math.Max(1,ClientSize.Width-S(28)),top),Color.FromArgb(176,188,208),TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        using(var brush=new SolidBrush(Color.FromArgb(5,6,9)))g.FillRectangle(brush,area);
        if(picture!=null&&picture.Width>0&&picture.Height>0){
            double factor=Math.Min((double)area.Width/picture.Width,(double)area.Height/picture.Height);
            int w=Math.Max(1,(int)Math.Round(picture.Width*factor)),h=Math.Max(1,(int)Math.Round(picture.Height*factor));
            int x=area.X+(area.Width-w)/2,y=area.Y+(area.Height-h)/2;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.DrawImage(picture,new Rectangle(x,y,w,h));
        }
        using(var pen=new Pen(UiTheme.AccentLine,1f))g.DrawRectangle(pen,area.X,area.Y,Math.Max(1,area.Width-1),Math.Max(1,area.Height-1));
    }
    protected override void OnMouseClick(MouseEventArgs e){base.OnMouseClick(e);Close();}
    protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Escape||e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space){Close();e.Handled=true;}base.OnKeyDown(e);}
}

sealed class OverwriteConfirmForm:Form {
    readonly float scale;
    WellPanel well;TextBox list;ActionButton confirmButton,cancelButton;Label warning;
    public OverwriteConfirmForm(MainForm owner,string[] paths){
        scale=Math.Max(1F,owner.UiScale);
        Text="确认覆盖源视频";FormBorderStyle=FormBorderStyle.FixedDialog;ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;MinimizeBox=false;MaximizeBox=false;AutoScaleMode=AutoScaleMode.None;
        BackColor=UiTheme.Background;ForeColor=UiTheme.Ink;Font=owner.ScaleFont(UiTheme.BaseFont);
        ClientSize=new Size(S(620),S(400));
        warning=new Label{Text="以下源视频将被覆盖，原文件无法恢复：",AutoSize=false,ForeColor=UiTheme.Danger,BackColor=UiTheme.Background,Font=owner.ScaleFont(UiTheme.BaseFont),TextAlign=ContentAlignment.MiddleLeft};
        well=new WellPanel{BackColor=UiTheme.Background,FillColor=UiTheme.Input,BorderColor=UiTheme.ControlLine,Radius=S(8)};
        list=new TextBox{Multiline=true,ReadOnly=true,WordWrap=false,ScrollBars=ScrollBars.Both,BorderStyle=BorderStyle.None,BackColor=UiTheme.Input,ForeColor=UiTheme.Ink,Font=owner.ScaleFont(UiTheme.BaseFont),Text=string.Join("\r\n",paths??new string[0])};
        well.Controls.Add(list);
        confirmButton=new ActionButton{Text="确认覆盖",Primary=true,DialogResult=DialogResult.OK,Font=owner.ScaleFont(UiTheme.ButtonFont),BackColor=UiTheme.Background};
        cancelButton=new ActionButton{Text="取消",DialogResult=DialogResult.Cancel,Font=owner.ScaleFont(UiTheme.ButtonFont),BackColor=UiTheme.Background};
        Controls.AddRange(new Control[]{warning,well,confirmButton,cancelButton});
        AcceptButton=cancelButton;CancelButton=cancelButton;
    }
    int S(int value){return Math.Max(1,(int)Math.Round(value*scale));}
    protected override void OnLayout(LayoutEventArgs e){
        base.OnLayout(e);if(well==null)return;
        int pad=S(20),buttonWidth=S(112),buttonHeight=S(36),width=ClientSize.Width,height=ClientSize.Height;
        warning.SetBounds(pad,pad,width-2*pad,S(26));
        int buttonsTop=height-pad-buttonHeight;
        well.SetBounds(pad,warning.Bottom+S(8),width-2*pad,Math.Max(S(40),buttonsTop-S(12)-warning.Bottom-S(8)));
        list.SetBounds(S(10),S(10),Math.Max(S(20),well.Width-S(20)),Math.Max(S(20),well.Height-S(20)));
        cancelButton.SetBounds(width-pad-buttonWidth,buttonsTop,buttonWidth,buttonHeight);
        confirmButton.SetBounds(cancelButton.Left-S(10)-buttonWidth,buttonsTop,buttonWidth,buttonHeight);
    }
    protected override void OnShown(EventArgs e){
        base.OnShown(e);if(list!=null&&list.TextLength>0){list.SelectionStart=0;list.SelectionLength=0;}
        ActiveControl=cancelButton;cancelButton.Focus();
    }
}

sealed partial class MainForm {
    MediaTabs mediaTabs;int activeMediaPage;
    // SUP preview
    WellPanel previewFilesFrame,previewRowsFrame;
    Panel previewHeader,previewPagerLine;
    Label previewRange;
    ActionButton previewFirst,previewLast;
    Panel previewPage;Surface previewFilesCard,previewCard;ScrollHost previewRowsScroll;SectionTitle previewLeftTitle,previewSectionTitle;Label previewInfo,previewPageLabel,previewJumpLabel,previewJumpUnit,previewEmpty;
    TextBox previewDirBox,previewSearchBox,previewJumpBox;InputShell previewDirShell,previewSearchShell,previewJumpShell;
    ActionButton previewBrowse,previewOpen,previewRefresh,previewUseOutput,previewPrev,previewNext,previewJumpButton;
    MediaListBox previewList;PreviewRow[] previewRows;PreviewFileEntry[] previewFilesAll=new PreviewFileEntry[0];
    PreviewSession previewSession;PreviewCue[] previewCues;CancellationTokenSource previewPageCts;
    string previewLoadedPath="";int previewWidth,previewHeight,previewPageIndex,previewPageCount,previewGeneration,previewListGeneration;
    bool previewListSyncing,previewLoading,previewDefaultsDone;
    // MKV mux
    Panel muxPage;Surface muxLeftCard,muxRightCard;ScrollHost muxLeftScroll,muxRowsScroll;Panel muxLeftPanel,muxRowsHost;SectionTitle muxLeftTitle,muxRightTitle;
    TextBox muxVideoDirBox,muxSupDirBox,muxCustomBox,muxOutputBox,muxToolBox;
    InputShell muxVideoDirShell,muxSupDirShell,muxCustomShell,muxOutputShell,muxToolShell;
    Panel muxVideoField,muxSupField,muxLanguageField,muxCustomField,muxOutputField,muxToolField;
    ActionButton muxBrowseVideo,muxBrowseSup,muxScanButton,muxBrowseOutput,muxBrowseTool,muxSubmitButton,muxCancelButton;
    UiSelect muxLanguage;UiCheckBox muxOverwrite,muxSelectAll;
    Label muxOverwriteWarning,muxOutputHint,muxToolWarning,muxStatus,muxCount,muxEmpty;
    UiProgress muxProgress;NoticeLabel muxNotice;
    readonly List<MuxRow> muxRows=new List<MuxRow>();readonly List<string> muxLanguageCodes=new List<string>();string[] muxSubtitles=new string[0];
    CancellationTokenSource muxCts;bool muxRunning,muxScanning,muxDefaultsDone,muxToolDetected,muxToolDetecting,muxToolTouched,muxSettingTool,muxToolInputVisible=true,muxSync,muxBuilding;
    int muxScanGeneration;string muxVideoDirSeen="",muxSupDirSeen="";bool muxSettingDirs;

    void BuildMediaPages(){
        mediaTabs=new MediaTabs(new[]{"转换工作台","SUP 预览","MKV 封装"},new[]{UiIcon.Sliders,UiIcon.Eye,UiIcon.Box});
        headerPanel.Controls.Add(mediaTabs);
        mediaTabs.SelectedIndexChanged+=(s,e)=>SetActiveMediaPage(mediaTabs.SelectedIndex);
        BuildPreviewPage();
        BuildMuxPage();
        FormClosed+=(s,e)=>{muxScanGeneration++;previewListGeneration++;ReleasePreview();CancelPreviewPageWorker();if(muxCts!=null){try{muxCts.Cancel();}catch{}}};
    }
    void SetActiveMediaPage(int index){
        index=Math.Max(0,Math.Min(2,index));if(activeMediaPage==index)return;
        activeMediaPage=index;
        if(mediaTabs.SelectedIndex!=index)mediaTabs.SelectedIndex=index;
        bool work=index==0;
        filesCard.Visible=settingsCard.Visible=logsCard.Visible=work;
        previewPage.Visible=index==1;muxPage.Visible=index==2;
        if(index==1){EnsurePreviewDefaults();previewPage.BringToFront();}
        else if(index==2){EnsureMuxDefaults();muxPage.BringToFront();}
        LayoutInterface();
    }
    string DefaultMediaDirectory(){
        if(!String.IsNullOrWhiteSpace(output.Text)){try{return Path.GetFullPath(output.Text.Trim());}catch{}}
        if(queue.Items.Count>0){string first=queue.Items[0].Tag as string;if(!String.IsNullOrEmpty(first)){try{return Path.GetDirectoryName(Path.GetFullPath(first))??"";}catch{}}}
        return "";
    }
    async void RunObserved(string context,Func<Task> action){
        try{await action();}
        catch(OperationCanceledException){}
        catch(Exception ex){try{Log("ERROR",context,ex.Message,ex.ToString());}catch{}}
    }

    // ---------- SUP preview ----------
    void BuildPreviewPage(){
        previewPage=new Panel{Visible=false,BackColor=UiTheme.Background};Controls.Add(previewPage);
        previewFilesCard=new Surface();previewCard=new Surface();
        previewPage.Controls.AddRange(new Control[]{previewFilesCard,previewCard});
        previewRowsScroll=new ScrollHost{AccessibleName="字幕条目"};
        // Borders belong to stationary parents, outside both scrolling viewports.
        previewFilesFrame=new WellPanel{FillColor=UiTheme.Surface,BorderColor=UiTheme.ControlLine};
        previewRowsFrame=new WellPanel{FillColor=UiTheme.Surface,BorderColor=UiTheme.ControlLine};
        previewFilesCard.Controls.Add(previewFilesFrame);
        previewCard.Controls.Add(previewRowsFrame);
        previewHeader=new Panel{BackColor=UiTheme.LogBackground,Font=UiTheme.TableFont,AccessibleName="行号、起止时间、时长、字幕位图"};
        previewHeader.Paint+=PaintPreviewHeader;
        previewRowsFrame.Controls.AddRange(new Control[]{previewHeader,previewRowsScroll});
        previewPagerLine=new Panel{BackColor=UiTheme.Divider};
        previewRange=UiLabel("",true);previewRange.TextAlign=ContentAlignment.MiddleRight;
        previewFirst=UiButton("首页",()=>StartPreviewPage(0,-1),false);
        previewLast=UiButton("末页",()=>StartPreviewPage(previewPageCount-1,-1),false);
        previewCard.Controls.AddRange(new Control[]{previewPagerLine,previewRange,previewFirst,previewLast});
        previewLeftTitle=new SectionTitle{Text="SUP 文件"};previewFilesCard.Controls.Add(previewLeftTitle);
        previewDirBox=new TextBox{Font=UiTheme.BaseFont};previewDirShell=Shell(previewDirBox);previewDirShell.AccessibleName="SUP 目录";previewDirBox.AccessibleName="SUP 目录";previewFilesCard.Controls.Add(previewDirShell);
        previewBrowse=UiButton("选择目录",PickPreviewDirectory,false);previewFilesCard.Controls.Add(previewBrowse);
        previewOpen=UiButton("打开 SUP",PickPreviewFile,false);previewFilesCard.Controls.Add(previewOpen);
        previewRefresh=UiButton("刷新",()=>RunObserved("刷新 SUP 文件列表",()=>RefreshPreviewFilesAsync(null)),false);previewFilesCard.Controls.Add(previewRefresh);
        previewUseOutput=UiButton("用输出目录",()=>SetPreviewDirectory(DefaultMediaDirectory()),false);previewFilesCard.Controls.Add(previewUseOutput);
        previewSearchBox=new TextBox{Font=UiTheme.BaseFont};previewSearchShell=Shell(previewSearchBox);previewSearchShell.AccessibleName="搜索 SUP 文件";previewSearchBox.AccessibleName="搜索 SUP 文件";previewFilesCard.Controls.Add(previewSearchShell);
        previewList=new MediaListBox();previewList.AccessibleName="SUP 文件列表";previewFilesFrame.Controls.Add(previewList);
        previewSectionTitle=new SectionTitle{Text="字幕预览"};previewCard.Controls.Add(previewSectionTitle);
        previewInfo=new Label{AutoSize=false,ForeColor=UiTheme.Muted,BackColor=UiTheme.Surface,Font=UiTheme.LabelFont,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Text="选择左侧 SUP 文件查看逐行字幕"};previewCard.Controls.Add(previewInfo);
        previewPrev=UiButton("上一页",()=>StartPreviewPage(previewPageIndex-1,-1),false);previewCard.Controls.Add(previewPrev);
        previewPageLabel=new Label{AutoSize=false,ForeColor=UiTheme.Body,BackColor=UiTheme.Surface,Font=UiTheme.BaseFont,TextAlign=ContentAlignment.MiddleCenter,Text="0 / 0"};previewCard.Controls.Add(previewPageLabel);
        previewNext=UiButton("下一页",()=>StartPreviewPage(previewPageIndex+1,-1),false);previewCard.Controls.Add(previewNext);
        previewJumpLabel=new Label{Text="跳至",AutoSize=false,ForeColor=UiTheme.Muted,BackColor=UiTheme.Surface,Font=UiTheme.SmallFont,TextAlign=ContentAlignment.MiddleRight};previewCard.Controls.Add(previewJumpLabel);
        previewJumpBox=new TextBox{Font=UiTheme.BaseFont,TextAlign=HorizontalAlignment.Center};previewJumpShell=Shell(previewJumpBox);previewJumpShell.AccessibleName="跳转行号";previewJumpBox.AccessibleName="跳转行号";previewCard.Controls.Add(previewJumpShell);
        previewJumpUnit=new Label{Text="行",AutoSize=false,ForeColor=UiTheme.Muted,BackColor=UiTheme.Surface,Font=UiTheme.SmallFont,TextAlign=ContentAlignment.MiddleLeft};previewCard.Controls.Add(previewJumpUnit);
        previewJumpButton=UiButton("跳转",JumpPreview,false);previewCard.Controls.Add(previewJumpButton);
        previewEmpty=new Label{Text="选择左侧 SUP 文件，逐行查看 PGS 字幕位图",AutoSize=false,ForeColor=UiTheme.Muted,BackColor=UiTheme.Surface,Font=UiTheme.BaseFont,TextAlign=ContentAlignment.MiddleCenter};previewRowsScroll.Content.Controls.Add(previewEmpty);
        previewRows=new PreviewRow[20];
        for(int i=0;i<previewRows.Length;i++){
            var row=new PreviewRow{Visible=false};previewRows[i]=row;previewRowsScroll.Content.Controls.Add(row);row.Activate+=ShowPreviewLarge;
        }
        previewDirBox.HandleCreated+=(s,e)=>SetEditHint(previewDirBox.Handle,0x1501,new IntPtr(1),"SUP 目录");
        previewSearchBox.HandleCreated+=(s,e)=>SetEditHint(previewSearchBox.Handle,0x1501,new IntPtr(1),"搜索文件名");
        previewJumpBox.HandleCreated+=(s,e)=>SetEditHint(previewJumpBox.Handle,0x1501,new IntPtr(1),"行号");
        previewList.SelectedIndexChanged+=(s,e)=>{if(previewListSyncing||applyingUiScale||Disposing||IsDisposed)return;var entry=previewList.SelectedItem as PreviewFileEntry;if(entry!=null)LoadPreviewEntry(entry);};
        previewSearchBox.TextChanged+=(s,e)=>{if(!previewListSyncing)ApplyPreviewFilter(null);};
        previewDirBox.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;SetPreviewDirectory(previewDirBox.Text.Trim());}};
        previewJumpBox.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;JumpPreview();}};
        tips.SetToolTip(previewBrowse,"选择包含 SUP 文件的目录");tips.SetToolTip(previewOpen,"直接选择要预览的 SUP 文件");tips.SetToolTip(previewRefresh,"重新扫描目录中的 SUP 文件");tips.SetToolTip(previewUseOutput,"使用默认输出目录作为 SUP 目录");
        UpdatePreviewPager();
    }
    void EnsurePreviewDefaults(){
        if(previewDefaultsDone)return;previewDefaultsDone=true;
        previewDirBox.Text=DefaultMediaDirectory();SetPreviewInfo("选择左侧 SUP 文件查看逐行字幕",false);
        RunObserved("刷新 SUP 文件列表",()=>RefreshPreviewFilesAsync(null));
    }
    void SetPreviewInfo(string text,bool error){
        previewInfo.Text=text??"";previewInfo.ForeColor=error?UiTheme.Danger:UiTheme.Muted;tips.SetToolTip(previewInfo,previewInfo.Text);
    }
    void UpdatePreviewInfoSummary(){
        if(String.IsNullOrEmpty(previewLoadedPath)){SetPreviewInfo("选择左侧 SUP 文件查看逐行字幕",false);return;}
        SetPreviewInfo(Path.GetFileName(previewLoadedPath)+" · "+previewWidth+"×"+previewHeight+" · "+(previewCues==null?0:previewCues.Length)+" 条",false);
    }
    void PickPreviewDirectory(){
        using(var d=new FolderBrowserDialog{Description="选择 SUP 文件所在目录"}){
            string current=previewDirBox.Text.Trim();if(current.Length>0&&Directory.Exists(current))d.SelectedPath=current;
            if(d.ShowDialog(this)==DialogResult.OK)SetPreviewDirectory(d.SelectedPath);
        }
    }
    void SetPreviewDirectory(string dir){
        previewDirBox.Text=dir??"";
        ResetPreviewLoaded();
        previewListGeneration++;previewFilesAll=new PreviewFileEntry[0];ApplyPreviewFilter(null);
        RunObserved("刷新 SUP 文件列表",()=>RefreshPreviewFilesAsync(null));
    }
    void PickPreviewFile(){
        using(var d=new OpenFileDialog{Title="打开 SUP 文件",Filter="PGS 字幕 (*.sup)|*.sup",CheckFileExists=true}){
            string current=previewDirBox.Text.Trim();if(current.Length>0&&Directory.Exists(current))d.InitialDirectory=current;
            if(d.ShowDialog(this)==DialogResult.OK){string file=Path.GetFullPath(d.FileName);previewDirBox.Text=Path.GetDirectoryName(file)??"";RunObserved("打开 SUP 文件",()=>RefreshPreviewFilesAsync(file));}
        }
    }
    async Task RefreshPreviewFilesAsync(string preferredPath){
        int generation=++previewListGeneration;
        string dir=previewDirBox.Text.Trim();
        if(dir.Length==0){
            if(IsDisposed||generation!=previewListGeneration)return;
            previewFilesAll=new PreviewFileEntry[0];ApplyPreviewFilter(null);SetPreviewInfo("选择 SUP 目录或打开 SUP 文件",false);return;
        }
        if(!Directory.Exists(dir)){
            if(IsDisposed||generation!=previewListGeneration)return;
            previewFilesAll=new PreviewFileEntry[0];ResetPreviewLoaded();ApplyPreviewFilter(null);SetPreviewInfo("目录不存在："+dir,true);return;
        }
        string[] files;
        try{files=await Task.Run(()=>DesktopMux.Scan(dir,".sup"));}
        catch(Exception ex){
            if(IsDisposed||generation!=previewListGeneration)return;
            previewFilesAll=new PreviewFileEntry[0];ResetPreviewLoaded();ApplyPreviewFilter(null);SetPreviewInfo("读取目录失败："+ex.Message,true);return;
        }
        if(IsDisposed||generation!=previewListGeneration)return;
        var entries=(files??new string[0]).Select(p=>new PreviewFileEntry(p)).ToArray();
        previewFilesAll=entries;
        ApplyPreviewFilter(preferredPath);
        if(entries.Length==0&&generation==previewListGeneration)SetPreviewInfo("目录中没有 SUP 文件",false);
    }
    PreviewFileEntry FindPreviewFile(string path){
        if(String.IsNullOrEmpty(path))return null;
        for(int i=0;i<previewFilesAll.Length;i++)if(String.Equals(previewFilesAll[i].Path,path,StringComparison.OrdinalIgnoreCase))return previewFilesAll[i];
        return null;
    }
    int FindPreviewItem(string path){
        if(String.IsNullOrEmpty(path))return -1;
        for(int i=0;i<previewList.Items.Count;i++){var entry=previewList.Items[i] as PreviewFileEntry;if(entry!=null&&String.Equals(entry.Path,path,StringComparison.OrdinalIgnoreCase))return i;}
        return -1;
    }
    void ApplyPreviewFilter(string preferredPath){
        previewListSyncing=true;
        try{
            previewList.BeginUpdate();
            try{
                previewList.Items.Clear();
                string filter=previewSearchBox.Text.Trim();
                foreach(var entry in previewFilesAll)if(filter.Length==0||entry.Name.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0)previewList.Items.Add(entry);
            }finally{previewList.EndUpdate();}
            if(!String.IsNullOrEmpty(preferredPath)){
                int preferredIndex=FindPreviewItem(preferredPath);
                if(preferredIndex>=0){
                    previewList.SelectedIndex=preferredIndex;bool same=String.Equals(preferredPath,previewLoadedPath,StringComparison.OrdinalIgnoreCase);
                    previewListSyncing=false;if(!same){var entry=FindPreviewFile(preferredPath);if(entry!=null)LoadPreviewEntry(entry);}
                    return;
                }
            }
            if(!String.IsNullOrEmpty(previewLoadedPath)){
                int loadedIndex=FindPreviewItem(previewLoadedPath);
                if(loadedIndex>=0){previewList.SelectedIndex=loadedIndex;return;}
                previewList.SelectedIndex=-1;
                if(FindPreviewFile(previewLoadedPath)!=null)return;
                previewListSyncing=false;ResetPreviewLoaded();previewListSyncing=true;previewList.SelectedIndex=-1;
            }
            if(previewList.Items.Count>0){
                previewList.SelectedIndex=0;var first=(PreviewFileEntry)previewList.Items[0];
                previewListSyncing=false;LoadPreviewEntry(first);return;
            }
            previewList.SelectedIndex=-1;previewListSyncing=false;UpdatePreviewPager();if(uiReady)LayoutInterface();
        }finally{previewListSyncing=false;}
    }
    void LoadPreviewEntry(PreviewFileEntry entry){
        if(entry==null)return;previewLoadedPath=entry.Path;RunObserved("打开 SUP 文件",()=>OpenPreviewAsync(entry.Path));
    }
    void ResetPreviewLoaded(){
        previewLoadedPath="";ReleasePreview();previewLoading=false;previewCues=null;previewWidth=previewHeight=0;previewPageIndex=previewPageCount=0;
        CancelPreviewPageWorker();ClearPreviewRows();UpdatePreviewPager();SetPreviewInfo("选择左侧 SUP 文件查看逐行字幕",false);
        if(uiReady)LayoutInterface();
    }
    void ReleasePreview(){
        previewGeneration++;CancelPreviewPageWorker();var session=previewSession;previewSession=null;if(session!=null)session.Close();
    }
    void CancelPreviewPageWorker(){
        if(previewPageCts!=null){var cts=previewPageCts;previewPageCts=null;try{cts.Cancel();}catch(ObjectDisposedException){}}
    }
    void ClearPreviewRows(){
        if(previewRows==null)return;
        for(int i=0;i<previewRows.Length;i++){var row=previewRows[i];if(row==null)continue;row.ClearImage();row.Visible=false;}
    }
    void UpdatePreviewPager(){
        if(previewPrev==null)return;
        bool has=previewCues!=null&&previewCues.Length>0;
        previewFirst.Enabled=previewPrev.Enabled=has&&previewPageIndex>0;
        previewLast.Enabled=previewNext.Enabled=has&&previewPageIndex<previewPageCount-1;
        int start=previewPageIndex*previewRows.Length;
        previewRange.Text=has?"每页 "+previewRows.Length+" 条 · 当前第 "+(start+1)+"–"+Math.Min(start+previewRows.Length,previewCues.Length)+" 条":"";
        previewPageLabel.Text=has?((previewPageIndex+1)+" / "+Math.Max(1,previewPageCount)):"0 / 0";
        previewJumpBox.Enabled=has;previewJumpButton.Enabled=has;
    }
    void JumpPreview(){
        if(previewCues==null||previewCues.Length==0)return;
        int row;if(!int.TryParse(previewJumpBox.Text.Trim(),out row)||row<1||row>previewCues.Length){SetPreviewInfo("请输入 1–"+previewCues.Length+" 之间的行号",true);return;}
        previewJumpBox.Text="";UpdatePreviewInfoSummary();StartPreviewPage((row-1)/20,(row-1)%20);
    }
    void ShowPreviewLarge(PreviewRow row){
        if(row==null||row.Image==null||IsDisposed)return;
        int number=row.Number;
        string caption="第 "+number.ToString(CultureInfo.InvariantCulture)+" 条 · "+PreviewRow.FormatTime(row.StartMs)+" → "+PreviewRow.FormatTime(row.EndMs)+" · "+PreviewRow.FormatDuration(row.EndMs-row.StartMs)+(row.Forced?" · 强制":"");
        using(var viewer=new PgsViewerForm(this,row.Image,caption))viewer.ShowDialog(this);
    }
    async Task OpenPreviewAsync(string path){
        ReleasePreview();int generation=++previewGeneration;
        previewLoading=true;previewCues=null;previewWidth=previewHeight=0;previewPageIndex=previewPageCount=0;ClearPreviewRows();
        var session=new PreviewSession();previewSession=session;CancellationToken token=session.Token;
        SetPreviewInfo("正在读取 "+Path.GetFileName(path)+"…",false);UpdatePreviewPager();if(uiReady)LayoutInterface();
        try{
            PreviewLoadResult result=await Task.Run(()=>{
                token.ThrowIfCancellationRequested();
                PgsDocument doc=PgsDocument.Open(path,token);
                if(doc==null)throw new InvalidOperationException("无法打开 SUP 文件。");
                if(!session.Attach(doc)){try{doc.Dispose();}catch{}throw new OperationCanceledException();}
                var loaded=new PreviewLoadResult();
                session.Run(d=>{
                    token.ThrowIfCancellationRequested();
                    loaded.Width=d.Width;loaded.Height=d.Height;
                    int count=d.Count;if(count<0)count=0;
                    var cues=new PreviewCue[count];
                    for(int i=0;i<count;i++){
                        token.ThrowIfCancellationRequested();PgsCue cue=d.GetCue(i);
                        cues[i].StartMs=cue.StartMs;cues[i].EndMs=cue.EndMs;cues[i].Forced=cue.Forced;
                    }
                    loaded.Cues=cues;
                });
                return loaded;
            });
            if(IsDisposed||generation!=previewGeneration||previewSession!=session||token.IsCancellationRequested)return;
            previewLoading=false;previewCues=result.Cues??new PreviewCue[0];previewWidth=result.Width;previewHeight=result.Height;
            previewPageCount=previewCues.Length==0?0:(previewCues.Length+19)/20;previewPageIndex=0;
            UpdatePreviewInfoSummary();
            if(previewPageCount>0)StartPreviewPage(0,-1);else{UpdatePreviewPager();LayoutInterface();}
        }catch(OperationCanceledException){
            if(IsDisposed||generation!=previewGeneration||previewSession!=session)return;
            previewLoading=false;UpdatePreviewPager();SetPreviewInfo("读取已取消",true);LayoutInterface();
        }catch(Exception ex){
            if(IsDisposed||generation!=previewGeneration||previewSession!=session)return;
            previewLoading=false;previewSession=null;session.Close();previewCues=null;previewWidth=previewHeight=0;previewPageCount=0;
            CancelPreviewPageWorker();ClearPreviewRows();UpdatePreviewPager();SetPreviewInfo("读取失败："+ex.Message,true);LayoutInterface();
        }
    }
    void StartPreviewPage(int page,int scrollRow){
        if(previewSession==null||previewCues==null||previewCues.Length==0){UpdatePreviewPager();return;}
        var session=previewSession;int generation=previewGeneration;CancellationToken token=session.Token;
        CancelPreviewPageWorker();ClearPreviewRows();
        previewPageIndex=Math.Max(0,Math.Min(previewPageCount-1,page));int pageNumber=previewPageIndex;
        var pageCts=CancellationTokenSource.CreateLinkedTokenSource(token);previewPageCts=pageCts;CancellationToken pageToken=pageCts.Token;
        int start=pageNumber*20,count=Math.Min(20,previewCues.Length-start);
        for(int i=0;i<count;i++){var row=previewRows[i];var cue=previewCues[start+i];row.SetCue(start+i+1,cue.StartMs,cue.EndMs,cue.Forced);row.ClearImage();row.Visible=true;}
        UpdatePreviewPager();LayoutInterface();
        previewRowsScroll.SetOffset(scrollRow>=0&&scrollRow<count?previewRows[scrollRow].Top:0);
        Task.Run(()=>{
            try{
                for(int r=0;r<count;r++){
                    pageToken.ThrowIfCancellationRequested();
                    int index=start+r;Bitmap bitmap=null;
                    try{
                        int width=0,height=0;byte[] bgra=null;
                        session.Run(d=>{
                            pageToken.ThrowIfCancellationRequested();
                            var rendered=d.Render(index,pageToken);
                            width=rendered.Width;height=rendered.Height;bgra=rendered.Bgra;
                        });
                        pageToken.ThrowIfCancellationRequested();
                        bitmap=CreatePreviewBitmap(width,height,bgra,pageToken);
                    }catch(OperationCanceledException){throw;}
                    catch(Exception){
                        if(generation!=previewGeneration)return;
                        PostPreviewError(session,pageCts,pageNumber,r);continue;
                    }
                    pageToken.ThrowIfCancellationRequested();
                    if(generation!=previewGeneration||previewSession!=session){if(bitmap!=null)bitmap.Dispose();return;}
                    PostPreviewBitmap(session,pageCts,pageNumber,r,bitmap);
                }
            }catch(OperationCanceledException){}
            catch(Exception){}
        });
    }
    static Bitmap CreatePreviewBitmap(int width,int height,byte[] bgra,CancellationToken token){
        if(width<=0||height<=0||bgra==null||bgra.Length<(long)width*height*4)throw new InvalidOperationException("位图数据无效。");
        token.ThrowIfCancellationRequested();
        var bitmap=new Bitmap(width,height,PixelFormat.Format32bppArgb);
        try{
            var data=bitmap.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            try{
                int rowBytes=width*4;
                for(int y=0;y<height;y++){
                    token.ThrowIfCancellationRequested();
                    Marshal.Copy(bgra,y*rowBytes,IntPtr.Add(data.Scan0,y*data.Stride),rowBytes);
                }
            }finally{bitmap.UnlockBits(data);}
            return bitmap;
        }catch{bitmap.Dispose();throw;}
    }
    void PostPreviewBitmap(PreviewSession session,CancellationTokenSource pageCts,int pageNumber,int rowIndex,Bitmap bitmap){
        try{
            if(IsDisposed||!IsHandleCreated){if(bitmap!=null)bitmap.Dispose();return;}
            BeginInvoke((Action)(()=>{
                if(IsDisposed||previewSession!=session||previewPageCts!=pageCts||previewPageIndex!=pageNumber||rowIndex<0||rowIndex>=previewRows.Length){if(bitmap!=null)bitmap.Dispose();return;}
                previewRows[rowIndex].SetBitmap(bitmap);
            }));
        }catch{if(bitmap!=null)bitmap.Dispose();}
    }
    void PostPreviewError(PreviewSession session,CancellationTokenSource pageCts,int pageNumber,int rowIndex){
        try{
            if(IsDisposed||!IsHandleCreated)return;
            BeginInvoke((Action)(()=>{
                if(IsDisposed||previewSession!=session||previewPageCts!=pageCts||previewPageIndex!=pageNumber||rowIndex<0||rowIndex>=previewRows.Length)return;
                previewRows[rowIndex].SetError("无法渲染");
            }));
        }catch{}
    }

    // ---------- MKV mux ----------
    Panel MuxField(string caption,Control primary,params Control[] trailing){
        var panel=new Panel{BackColor=UiTheme.Surface};
        var label=new Label{Text=caption,AutoSize=false,ForeColor=UiTheme.Muted,BackColor=UiTheme.Surface,Font=UiTheme.SmallFont,TextAlign=ContentAlignment.MiddleLeft};
        panel.Controls.Add(label);panel.Controls.Add(primary);
        foreach(var item in trailing)panel.Controls.Add(item);
        var shell=primary as InputShell;
        if(shell!=null){shell.AccessibleName=caption;shell.Inner.AccessibleName=caption;}else primary.AccessibleName=caption;
        panel.Layout+=(s,e)=>{
            int labelHeight=Math.Max(UiTheme.Pixels(panel,16),label.Font.Height+UiTheme.Pixels(panel,2)),gap=UiTheme.Pixels(panel,4),rowHeight=FieldHeight(panel);
            int top=labelHeight+gap;label.SetBounds(0,0,panel.Width,labelHeight);
            int right=panel.Width;bool showPrimary=primary!=muxToolShell||muxToolInputVisible;
            if(!showPrimary&&trailing.Length==1){trailing[0].SetBounds(0,top,panel.Width,rowHeight);return;}
            for(int i=trailing.Length-1;i>=0;i--){int width=PreferredButtonWidth(trailing[i].Text,84,24);trailing[i].SetBounds(right-width,top,width,rowHeight);right-=width+UiTheme.Pixels(panel,8);}
            if(showPrimary)primary.SetBounds(0,top,Math.Max(UiTheme.Pixels(panel,40),right),rowHeight);
        };
        return panel;
    }
    int MuxFieldHeight(Control panel){
        int labelHeight=Math.Max(UiTheme.Pixels(panel,16),ScaleFont(UiTheme.SmallFont).Height+UiTheme.Pixels(panel,2));
        return labelHeight+UiTheme.Pixels(panel,4)+FieldHeight(panel);
    }
    TextBox HintBox(string hint){
        var box=new TextBox{Font=UiTheme.BaseFont};
        box.HandleCreated+=(s,e)=>SetEditHint(box.Handle,0x1501,new IntPtr(1),hint);
        return box;
    }
    void BuildMuxPage(){
        muxPage=new Panel{Visible=false,BackColor=UiTheme.Background};Controls.Add(muxPage);
        muxLeftCard=new Surface{BackColor=UiTheme.Background};muxRightCard=new Surface{BackColor=UiTheme.Background};muxPage.Controls.Add(muxLeftCard);muxPage.Controls.Add(muxRightCard);
        muxLeftTitle=new SectionTitle{Text="封装设置"};muxLeftCard.Controls.Add(muxLeftTitle);
        muxLeftScroll=new ScrollHost{BackColor=UiTheme.Surface};muxLeftScroll.Content.BackColor=UiTheme.Surface;muxLeftCard.Controls.Add(muxLeftScroll);
        muxLeftPanel=muxLeftScroll.Content;
        muxVideoDirBox=HintBox("视频所在目录");muxVideoDirShell=Shell(muxVideoDirBox);muxBrowseVideo=UiButton("选择目录",PickMuxVideoDirectory,false);
        muxVideoField=MuxField("视频目录",muxVideoDirShell,muxBrowseVideo);muxLeftPanel.Controls.Add(muxVideoField);
        muxSupDirBox=HintBox("SUP 字幕所在目录");muxSupDirShell=Shell(muxSupDirBox);muxBrowseSup=UiButton("选择目录",PickMuxSupDirectory,false);
        muxSupField=MuxField("SUP 目录",muxSupDirShell,muxBrowseSup);muxLeftPanel.Controls.Add(muxSupField);
        muxScanButton=UiButton("扫描视频与 SUP",()=>RunObserved("扫描 MKV 素材",()=>ScanMuxAsync()),false);muxScanButton.Soft=true;muxLeftPanel.Controls.Add(muxScanButton);
        muxLanguage=new UiSelect{BackColor=UiTheme.Surface,Font=UiTheme.BaseFont};muxLanguage.AccessibleName="字幕轨语言";
        muxLanguageField=MuxField("字幕轨语言",muxLanguage);muxLeftPanel.Controls.Add(muxLanguageField);
        muxCustomBox=HintBox("自定义语言代码，例如 zh-Hans");muxCustomShell=Shell(muxCustomBox);
        muxCustomField=MuxField("自定义语言代码",muxCustomShell);muxCustomField.Visible=false;muxLeftPanel.Controls.Add(muxCustomField);
        muxOutputBox=HintBox("留空：视频所在目录");muxOutputShell=Shell(muxOutputBox);muxBrowseOutput=UiButton("选择目录",PickMuxOutputDirectory,false);
        muxOutputField=MuxField("输出父目录",muxOutputShell,muxBrowseOutput);muxLeftPanel.Controls.Add(muxOutputField);
        muxOutputHint=new Label{AutoSize=false,ForeColor=UiTheme.Muted,BackColor=UiTheme.Surface,Font=UiTheme.SmallFont,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};muxLeftPanel.Controls.Add(muxOutputHint);
        muxOverwrite=new UiCheckBox{Text="覆盖源视频",BackColor=UiTheme.Surface};muxOverwrite.AccessibleName="覆盖源视频";muxLeftPanel.Controls.Add(muxOverwrite);
        muxOverwriteWarning=new Label{Text="覆盖后，原文件无法恢复。",AutoSize=false,ForeColor=UiTheme.Danger,BackColor=UiTheme.Surface,Font=UiTheme.SmallFont,TextAlign=ContentAlignment.MiddleLeft,Visible=false};muxLeftPanel.Controls.Add(muxOverwriteWarning);
        muxToolBox=HintBox("mkvmerge.exe 路径");muxToolShell=Shell(muxToolBox);muxBrowseTool=UiButton("选择文件",PickMuxTool,false);
        muxToolField=MuxField("mkvmerge 路径",muxToolShell,muxBrowseTool);muxLeftPanel.Controls.Add(muxToolField);
        muxToolWarning=new Label{Text="未找到 mkvmerge，请手动选择 mkvmerge.exe。",AutoSize=false,ForeColor=UiTheme.Danger,BackColor=UiTheme.Surface,Font=UiTheme.SmallFont,TextAlign=ContentAlignment.MiddleLeft,Visible=false};muxLeftPanel.Controls.Add(muxToolWarning);
        muxRightTitle=new SectionTitle{Text="视频与字幕"};muxRightCard.Controls.Add(muxRightTitle);
        muxCount=new PillLabel{RightAligned=true,Text="0 个视频 · 0 个 SUP"};muxRightCard.Controls.Add(muxCount);
        muxSelectAll=new UiCheckBox{Text="全选",BackColor=UiTheme.Surface};muxRightCard.Controls.Add(muxSelectAll);
        muxSubmitButton=UiButton("提交封装",()=>RunObserved("提交 MKV 封装",()=>SubmitMuxAsync()),true);muxRightCard.Controls.Add(muxSubmitButton);
        muxCancelButton=UiButton("取消",CancelMux,false);muxRightCard.Controls.Add(muxCancelButton);
        muxProgress=new UiProgress{BackColor=UiTheme.Surface};muxRightCard.Controls.Add(muxProgress);
        muxStatus=new Label{AutoSize=false,ForeColor=UiTheme.Muted,BackColor=UiTheme.Surface,Font=UiTheme.LabelFont,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Text="扫描后选择要封装的视频"};muxRightCard.Controls.Add(muxStatus);
        muxNotice=new NoticeLabel{IsError=true,Visible=false};muxRightCard.Controls.Add(muxNotice);
        muxRowsScroll=new ScrollHost{BackColor=UiTheme.Surface};muxRowsScroll.Content.BackColor=UiTheme.Surface;muxRightCard.Controls.Add(muxRowsScroll);
        muxRowsHost=muxRowsScroll.Content;
        muxEmpty=new Label{Text="设置视频与 SUP 目录后，点击左侧“扫描视频与 SUP”。",AutoSize=false,ForeColor=UiTheme.Muted,BackColor=UiTheme.Surface,Font=UiTheme.BaseFont,TextAlign=ContentAlignment.MiddleCenter};muxRowsHost.Controls.Add(muxEmpty);
        InitMuxLanguages();
        muxLanguage.SelectedIndexChanged+=(s,e)=>{muxCustomField.Visible=muxLanguage.SelectedIndex==muxLanguageCodes.Count;if(uiReady)LayoutInterface();};
        muxOverwrite.CheckedChanged+=(s,e)=>UpdateMuxOverwriteState();
        muxSelectAll.CheckedChanged+=(s,e)=>{if(muxSync||muxBuilding)return;bool value=muxSelectAll.Checked;foreach(var row in muxRows)if(row.Subtitle.Length>0)row.Check.Checked=value;UpdateMuxSelectAll();};
        muxVideoDirBox.TextChanged+=(s,e)=>{if(!muxOverwrite.Checked)UpdateMuxOutputHint();string value=muxVideoDirBox.Text??"";if(value==muxVideoDirSeen)return;muxVideoDirSeen=value;if(muxSettingDirs)return;ResetMuxForDirectoryChange();};
        muxSupDirBox.TextChanged+=(s,e)=>{string value=muxSupDirBox.Text??"";if(value==muxSupDirSeen)return;muxSupDirSeen=value;if(muxSettingDirs)return;ResetMuxForDirectoryChange();};
        muxOutputBox.TextChanged+=(s,e)=>UpdateMuxOutputHint();
        muxToolBox.TextChanged+=(s,e)=>{if(muxSettingTool)return;muxToolTouched=true;UpdateMuxToolState(true);};
        tips.SetToolTip(muxScanButton,"扫描视频目录中的 MKV 与 SUP 目录中的 SUP，并自动匹配");tips.SetToolTip(muxOverwrite,"封装成功后用成品替换源视频，原文件无法恢复");
        tips.SetToolTip(muxSubmitButton,"逐个视频在后台调用 mkvmerge 封装");tips.SetToolTip(muxLanguage,"写入 MKV 的字幕轨语言标记");
        UpdateMuxOutputHint();UpdateMuxToolState(false);UpdateMuxOverwriteState();UpdateMuxButtons();UpdateMuxSelectAll();
    }
    void InitMuxLanguages(){
        muxLanguageCodes.Clear();muxLanguageCodes.Add("zh-Hans");
        string[] codes=null;try{codes=DesktopMux.LanguageCodes;}catch{}
        if(codes!=null)foreach(string code in codes){
            if(String.IsNullOrEmpty(code))continue;bool exists=false;for(int i=0;i<muxLanguageCodes.Count;i++)if(muxLanguageCodes[i].Equals(code,StringComparison.OrdinalIgnoreCase)){exists=true;break;}
            if(!exists)muxLanguageCodes.Add(code);
        }
        muxLanguage.Items.Clear();
        for(int i=0;i<muxLanguageCodes.Count;i++){
            string code=muxLanguageCodes[i],display=null;
            if(code.Equals("zh-Hans",StringComparison.OrdinalIgnoreCase))display="简体中文 ("+code+")";
            else{
                string name="";try{name=DesktopMux.LanguageName(code)??"";}catch{}
                display=(name.Length>0&&!name.Equals(code,StringComparison.OrdinalIgnoreCase))?name+" ("+code+")":code;
            }
            muxLanguage.Items.Add(display);
        }
        muxLanguage.Items.Add("自定义…");muxLanguage.SelectedIndex=0;
    }
    string SelectedMuxLanguage(){
        int index=muxLanguage.SelectedIndex;if(index<0||index>muxLanguageCodes.Count)return "";
        if(index==muxLanguageCodes.Count)return muxCustomBox.Text.Trim();
        return muxLanguageCodes[index];
    }
    void EnsureMuxDefaults(){
        if(muxDefaultsDone)return;muxDefaultsDone=true;
        muxSettingDirs=true;try{string dir=DefaultMediaDirectory();muxVideoDirBox.Text=dir;muxSupDirBox.Text=dir;muxOutputBox.Text=dir;}finally{muxSettingDirs=false;}
        UpdateMuxOutputHint();DetectMuxTool();
    }
    void DetectMuxTool(){
        if(muxToolDetecting||muxToolDetected)return;muxToolDetecting=true;
        Task.Run(()=>{
            string found="";try{found=DesktopMux.FindTool()??"";}catch{}
            try{
                if(IsDisposed||!IsHandleCreated)return;
                BeginInvoke((Action)(()=>{
                    muxToolDetecting=false;muxToolDetected=true;
                    if(String.IsNullOrWhiteSpace(muxToolBox.Text)&&!String.IsNullOrWhiteSpace(found)){muxSettingTool=true;try{muxToolBox.Text=found;}finally{muxSettingTool=false;}}
                    UpdateMuxToolState(true);
                }));
            }catch{}
        });
    }
    void UpdateMuxToolState(bool layout){
        if(muxToolWarning==null)return;
        string path=muxToolBox.Text.Trim();
        bool showInput=!(muxToolDetected&&!muxToolTouched&&path.Length>0&&File.Exists(path));
        bool warning=path.Length>0?!File.Exists(path):(muxToolDetected||muxToolTouched);
        muxToolInputVisible=showInput;muxToolField.Visible=showInput;muxToolShell.Visible=showInput;muxToolWarning.Visible=warning;
        muxToolField.PerformLayout();
        if(layout&&uiReady)LayoutInterface();
    }
    void UpdateMuxOverwriteState(){
        if(muxOverwrite==null)return;
        bool overwrite=muxOverwrite.Checked;
        muxOverwriteWarning.Visible=overwrite;muxOutputField.Enabled=!overwrite;muxOutputHint.Visible=!overwrite;
        UpdateMuxOutputHint();if(uiReady)LayoutInterface();
    }
    void UpdateMuxOutputHint(){
        if(muxOutputHint==null)return;
        string parent=muxOutputBox.Text.Trim();
        if(parent.Length==0){string video=muxVideoDirBox.Text.Trim();string root=video.Length>0?video:"视频所在目录";muxOutputHint.Text="留空：已封装成品保存在 "+MuxOutputFolder(root);}
        else muxOutputHint.Text="已封装成品保存在："+MuxOutputFolder(parent);
    }
    string MuxOutputFolder(string parent){
        string root=(parent??"").Trim().TrimEnd('\\','/');
        return root.Length==0?"已封装":root+Path.DirectorySeparatorChar+"已封装";
    }
    void PickMuxVideoDirectory(){
        using(var d=new FolderBrowserDialog{Description="选择 MKV 视频所在目录"}){
            string current=muxVideoDirBox.Text.Trim();if(current.Length>0&&Directory.Exists(current))d.SelectedPath=current;
            if(d.ShowDialog(this)==DialogResult.OK){
                string previous=current;muxVideoDirBox.Text=d.SelectedPath;
                string parent=muxOutputBox.Text.Trim();if(parent.Length==0||parent.Equals(previous,StringComparison.OrdinalIgnoreCase))muxOutputBox.Text=d.SelectedPath;
                UpdateMuxOutputHint();LayoutInterface();
            }
        }
    }
    void PickMuxSupDirectory(){
        using(var d=new FolderBrowserDialog{Description="选择 SUP 字幕所在目录"}){
            string current=muxSupDirBox.Text.Trim();if(current.Length>0&&Directory.Exists(current))d.SelectedPath=current;
            if(d.ShowDialog(this)==DialogResult.OK){muxSupDirBox.Text=d.SelectedPath;LayoutInterface();}
        }
    }
    void PickMuxOutputDirectory(){
        using(var d=new FolderBrowserDialog{Description="选择已封装成品的输出父目录"}){
            string current=muxOutputBox.Text.Trim();if(current.Length>0&&Directory.Exists(current))d.SelectedPath=current;
            if(d.ShowDialog(this)==DialogResult.OK){muxOutputBox.Text=d.SelectedPath;UpdateMuxOutputHint();LayoutInterface();}
        }
    }
    void PickMuxTool(){
        using(var d=new OpenFileDialog{Title="选择 mkvmerge.exe",Filter="mkvmerge (mkvmerge.exe)|mkvmerge.exe|可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*",CheckFileExists=true}){
            string current=muxToolBox.Text.Trim();if(current.Length>0){try{string dir=Path.GetDirectoryName(current);if(!String.IsNullOrEmpty(dir)&&Directory.Exists(dir))d.InitialDirectory=dir;}catch{}}
            if(d.ShowDialog(this)==DialogResult.OK){muxToolDetected=true;muxToolTouched=true;muxToolBox.Text=Path.GetFullPath(d.FileName);UpdateMuxToolState(true);}
        }
    }
    void ShowMuxNotice(string text){
        if(muxNotice==null)return;
        bool visible=!String.IsNullOrEmpty(text);string value=text??"";
        bool changed=muxNotice.Visible!=visible||muxNotice.Text!=value;
        muxNotice.Text=value;muxNotice.Visible=visible;if(changed&&uiReady)LayoutInterface();
    }
    void SetMuxStatus(string text,Color color){
        if(muxStatus==null)return;
        muxStatus.Text=text??"";muxStatus.ForeColor=color;tips.SetToolTip(muxStatus,muxStatus.Text);
    }
    void UpdateMuxButtons(){
        if(muxSubmitButton==null)return;
        muxSubmitButton.Enabled=!muxRunning&&!muxScanning&&muxRows.Count>0;
        muxCancelButton.Enabled=muxRunning;
        if(muxScanButton!=null)muxScanButton.Enabled=!muxRunning&&!muxScanning;
    }
    void UpdateMuxSelectAll(){
        if(muxSelectAll==null)return;
        int selectable=0,checkedCount=0;
        foreach(var row in muxRows){if(row.Subtitle.Length>0){selectable++;if(row.Check.Checked)checkedCount++;}}
        muxSync=true;
        try{muxSelectAll.Enabled=!muxRunning&&!muxScanning&&selectable>0;muxSelectAll.Checked=selectable>0&&checkedCount==selectable;}finally{muxSync=false;}
        UpdateMuxButtons();
    }
    void SetMuxBusy(bool busy){
        muxLeftPanel.Enabled=!busy;muxRowsHost.Enabled=!busy;
        if(muxLeftScroll!=null)muxLeftScroll.Enabled=!busy;
        if(muxRowsScroll!=null)muxRowsScroll.Enabled=!busy;
        UpdateMuxSelectAll();UpdateMuxButtons();
    }
    void ResetMuxChecks(){
        if(muxSelectAll==null)return;
        muxSync=true;
        try{foreach(var row in muxRows)row.Check.Checked=false;muxSelectAll.Checked=false;}finally{muxSync=false;}
        UpdateMuxSelectAll();
    }
    void RegisterMuxRowFont(Control control,Font designFont){
        designFonts[control]=designFont;control.Font=ScaleFont(designFont);
    }
    MuxRow CreateMuxRow(MuxPair pair,string[] subtitles){
        string video=pair.Video??"";string kind=pair.MatchKind??"none";string match=pair.Subtitle??"";
        var row=new MuxRow{Video=video,MatchKind=kind};
        row.Panel=new Panel{BackColor=UiTheme.Surface};RegisterMuxRowFont(row.Panel,UiTheme.BaseFont);
        row.Check=new UiCheckBox{Text="",BackColor=UiTheme.Surface};RegisterMuxRowFont(row.Check,UiTheme.CheckFont);row.Check.AccessibleName="选择 "+Path.GetFileName(video);
        row.Name=new Label{Text=Path.GetFileName(video),AutoSize=false,AutoEllipsis=true,ForeColor=UiTheme.Ink,BackColor=UiTheme.Surface,TextAlign=ContentAlignment.MiddleLeft};RegisterMuxRowFont(row.Name,UiTheme.TableFont);
        row.Choice=new UiSelect{BackColor=UiTheme.Surface};RegisterMuxRowFont(row.Choice,UiTheme.BaseFont);row.Choice.AccessibleName="字幕 SUP："+Path.GetFileName(video);row.Choice.Items.Add("未选择 SUP");
        foreach(string sub in subtitles)row.Choice.Items.Add(Path.GetFileName(sub));
        int matched=String.IsNullOrEmpty(match)?-1:Array.FindIndex(subtitles,s=>String.Equals(s,match,StringComparison.OrdinalIgnoreCase));
        if(matched>=0){row.Subtitle=subtitles[matched];row.Choice.SelectedIndex=matched+1;}
        bool auto=matched>=0&&(kind=="exact"||kind=="keyword");
        row.Check.Enabled=row.Subtitle.Length>0;row.Check.Checked=auto;
        string kindText=kind=="exact"?"精确匹配":kind=="keyword"?"关键词匹配":kind=="ambiguous"?"存在多个候选，请确认":"未匹配，请选择 SUP";
        tips.SetToolTip(row.Name,video+"\r\n"+kindText);tips.SetToolTip(row.Choice,video+"\r\n"+kindText);tips.SetToolTip(row.Check,Path.GetFileName(video));
        row.Check.CheckedChanged+=(s,e)=>{if(muxBuilding||muxSync)return;UpdateMuxSelectAll();};
        row.Choice.SelectedIndexChanged+=(s,e)=>{
            if(muxBuilding)return;
            int index=row.Choice.SelectedIndex;row.Subtitle=index>=1&&index-1<subtitles.Length?subtitles[index-1]:"";
            if(row.Subtitle.Length==0){row.Check.Checked=false;row.Check.Enabled=false;}
            else{row.Check.Enabled=true;row.Check.Checked=true;}
            UpdateMuxSelectAll();
        };
        row.Panel.Controls.AddRange(new Control[]{row.Check,row.Name,row.Choice});
        return row;
    }
    void ClearMuxRows(){
        foreach(var row in muxRows){
            muxRowsHost.Controls.Remove(row.Panel);
            designFonts.Remove(row.Panel);designFonts.Remove(row.Check);designFonts.Remove(row.Name);designFonts.Remove(row.Choice);
            row.Panel.Dispose();
        }
        muxRows.Clear();
        if(muxRowsScroll!=null)muxRowsScroll.SetOffset(0);
    }
    void ClearMuxResults(){
        ClearMuxRows();muxSubtitles=new string[0];if(muxCount!=null)muxCount.Text="0 个视频 · 0 个 SUP";
        if(muxSelectAll!=null){muxSync=true;try{muxSelectAll.Checked=false;}finally{muxSync=false;}}
        UpdateMuxSelectAll();UpdateMuxButtons();
    }
    void ResetMuxForDirectoryChange(){
        muxScanGeneration++;muxScanning=false;muxOverwrite.Checked=false;ClearMuxResults();muxProgress.Value=0;ShowMuxNotice("");
        SetMuxStatus("目录已更改，请重新扫描视频与 SUP。",UiTheme.Muted);if(uiReady)LayoutInterface();
    }
    void BuildMuxRows(MuxScanResult result){
        ClearMuxRows();muxSubtitles=result==null||result.Subtitles==null?new string[0]:result.Subtitles;
        muxBuilding=true;
        try{
            if(result!=null&&result.Pairs!=null)foreach(var pair in result.Pairs){
                var row=CreateMuxRow(pair,muxSubtitles);muxRows.Add(row);muxRowsHost.Controls.Add(row.Panel);
            }
        }finally{muxBuilding=false;}
        muxCount.Text=muxRows.Count+" 个视频 · "+muxSubtitles.Length+" 个 SUP";
        UpdateMuxSelectAll();UpdateMuxButtons();LayoutInterface();
    }
    void LayoutMuxRow(MuxRow row,int width,int rowHeight){
        int checkWidth=U(24),checkSize=U(24);
        row.Check.SetBounds(0,Math.Max(0,(rowHeight-checkSize)/2),checkWidth,checkSize);
        int choiceWidth=Math.Max(U(150),Math.Min(U(480),(int)(width*0.47)));
        int choiceX=Math.Max(checkWidth+U(120),width-choiceWidth);
        int nameX=checkWidth+U(5),nameWidth=Math.Max(U(60),choiceX-U(10)-nameX);
        row.Name.SetBounds(nameX,0,nameWidth,rowHeight);
        row.Choice.SetBounds(choiceX,Math.Max(0,(rowHeight-U(36))/2),Math.Max(U(80),width-choiceX),U(36));
    }
    async Task ScanMuxAsync(){
        if(muxRunning||muxScanning)return;
        string videoDir=muxVideoDirBox.Text.Trim(),supDir=muxSupDirBox.Text.Trim();
        if(videoDir.Length==0){ShowMuxNotice("请选择视频目录。");return;}
        if(supDir.Length==0){ShowMuxNotice("请选择 SUP 目录。");return;}
        if(!Directory.Exists(videoDir)){ShowMuxNotice("视频目录不存在："+videoDir);return;}
        if(!Directory.Exists(supDir)){ShowMuxNotice("SUP 目录不存在："+supDir);return;}
        if(muxOutputBox.Text.Trim().Length==0){muxOutputBox.Text=videoDir;UpdateMuxOutputHint();}
        int generation=++muxScanGeneration;muxScanning=true;ShowMuxNotice("");ClearMuxResults();SetMuxStatus("正在扫描视频与 SUP…",UiTheme.Muted);LayoutInterface();
        try{
            var result=await Task.Run(()=>{
                string[] videos=DesktopMux.Scan(videoDir,".mkv")??new string[0];
                string[] subtitles=DesktopMux.Scan(supDir,".sup")??new string[0];
                MuxPair[] pairs=DesktopMux.Match(videos,subtitles)??new MuxPair[0];
                return new MuxScanResult{Videos=videos,Subtitles=subtitles,Pairs=pairs};
            });
            if(IsDisposed||generation!=muxScanGeneration)return;
            muxScanning=false;BuildMuxRows(result);muxProgress.Value=0;SetMuxStatus("扫描完成："+result.Videos.Length+" 个视频，"+result.Subtitles.Length+" 个 SUP。",UiTheme.Ink);
        }catch(Exception ex){
            if(IsDisposed||generation!=muxScanGeneration)return;
            muxScanning=false;ClearMuxResults();SetMuxStatus("扫描失败",UiTheme.Danger);ShowMuxNotice("扫描失败："+ex.Message);
        }finally{
            if(!IsDisposed&&generation==muxScanGeneration){muxScanning=false;UpdateMuxSelectAll();UpdateMuxButtons();LayoutInterface();}
        }
    }
    void CancelMux(){
        if(muxCts!=null){muxCancelButton.Enabled=false;try{muxCts.Cancel();}catch(ObjectDisposedException){}}
    }
    void MuxLog(string line){
        if(String.IsNullOrEmpty(line))return;
        if(IsDisposed||!IsHandleCreated)return;
        try{BeginInvoke((Action)(()=>{if(!IsDisposed)LogRaw(DateTime.Now.ToString("HH:mm:ss")+" [MKV] "+line);}));}catch(ObjectDisposedException){}catch(InvalidOperationException){}
    }
    async Task SubmitMuxAsync(){
        if(muxRunning||muxScanning)return;
        if(muxRows.Count==0){ShowMuxNotice("请先扫描视频与 SUP 字幕。");return;}
        string tool=muxToolBox.Text.Trim();
        if(tool.Length==0||!File.Exists(tool)){ShowMuxNotice("未找到 mkvmerge，请选择 mkvmerge.exe 路径。");UpdateMuxToolState(true);return;}
        string language=SelectedMuxLanguage();
        if(language.Length==0){ShowMuxNotice(muxLanguage.SelectedIndex==muxLanguageCodes.Count?"请输入自定义字幕轨语言代码。":"请选择字幕轨语言。");return;}
        var selected=new List<MuxRow>();
        foreach(var row in muxRows)if(row.Check.Checked&&row.Subtitle.Length>0)selected.Add(row);
        if(selected.Count==0){ShowMuxNotice("请至少勾选一个已选择 SUP 的视频。");return;}
        foreach(var row in selected){
            if(!File.Exists(row.Video)){ShowMuxNotice("视频文件不存在："+row.Video);return;}
            if(!File.Exists(row.Subtitle)){ShowMuxNotice("SUP 文件不存在："+row.Subtitle);return;}
        }
        bool overwrite=muxOverwrite.Checked;string videoDir=muxVideoDirBox.Text.Trim();
        string parent=overwrite?videoDir:muxOutputBox.Text.Trim();if(parent.Length==0)parent=videoDir;
        if(parent.Length==0){ShowMuxNotice("请选择输出父目录。");return;}
        if(overwrite){
            string[] paths=selected.Select(r=>r.Video).ToArray();
            using(var confirm=new OverwriteConfirmForm(this,paths)){
                if(confirm.ShowDialog(this)!=DialogResult.OK){ShowMuxNotice("");SetMuxStatus("已取消覆盖。",UiTheme.Warning);return;}
            }
        }
        ShowMuxNotice("");muxCts=new CancellationTokenSource();CancellationToken token=muxCts.Token;
        muxRunning=true;muxScanGeneration++;
        int total=selected.Count,ok=0,fail=0;var errors=new List<string>();
        muxProgress.Value=0;SetMuxStatus("准备封装 "+total+" 个视频…",UiTheme.AccentDeep);SetMuxBusy(true);
        Log("INFO","开始 MKV 封装","共 "+total+" 个视频；语言 "+language+(overwrite?"；覆盖源视频":"；输出父目录 "+parent),null);
        try{
            for(int i=0;i<total;i++){
                token.ThrowIfCancellationRequested();
                MuxRow row=selected[i];string video=row.Video,subtitle=row.Subtitle;
                SetMuxStatus("正在封装 "+(i+1)+"/"+total+"："+Path.GetFileName(video),UiTheme.AccentDeep);
                try{
                    string output=await Task.Run(()=>DesktopMux.Run(tool,video,subtitle,parent,language,overwrite,MuxLog,token),token);
                    ok++;if(!String.IsNullOrEmpty(output))Log("INFO","已封装 "+Path.GetFileName(video),output,null);
                }catch(OperationCanceledException){throw;}
                catch(Exception ex){fail++;errors.Add(Path.GetFileName(video)+"："+ex.Message);if(!IsDisposed)ShowMuxNotice(String.Join("\r\n",errors.ToArray()));}
                muxProgress.Value=(int)((i+1)*100.0/total);
            }
            muxProgress.Value=100;
            SetMuxStatus(fail==0?"封装完成：成功 "+ok+" 个。":"封装完成：成功 "+ok+"，失败 "+fail+"。",fail==0?UiTheme.Success:UiTheme.Warning);
            if(errors.Count>0)ShowMuxNotice(String.Join("\r\n",errors.ToArray()));
            Log(fail==0?"INFO":"WARN","MKV 封装完成","成功 "+ok+"，失败 "+fail+"。",null);
        }catch(OperationCanceledException){
            muxProgress.Value=(int)(ok*100.0/total);
            SetMuxStatus("已取消：成功 "+ok+"，失败 "+fail+"。",UiTheme.Warning);
            if(errors.Count>0)ShowMuxNotice(String.Join("\r\n",errors.ToArray()));
            Log("WARN","MKV 封装已取消","已完成 "+ok+"，失败 "+fail+"。",null);
        }catch(Exception ex){
            SetMuxStatus("封装失败",UiTheme.Danger);ShowMuxNotice("封装失败："+ex.Message);Log("ERROR","MKV 封装失败",ex.Message,ex.ToString());
        }finally{
            if(muxCts!=null){muxCts.Dispose();muxCts=null;}
            muxRunning=false;ResetMuxChecks();muxOverwrite.Checked=false;SetMuxBusy(false);
            if(closeAfterBatch&&cts==null&&!IsDisposed&&IsHandleCreated){try{BeginInvoke((Action)Close);}catch{}}
        }
    }

    // ---------- layout ----------
    void LayoutMediaPages(int margin,int header,int width){
        if(previewPage==null||muxPage==null)return;
        int top=header,pageHeight=Math.Max(U(180),ClientSize.Height-top-margin);
        previewPage.SetBounds(margin,top,width,pageHeight);muxPage.SetBounds(margin,top,width,pageHeight);
        if(previewList.ItemHeight!=U(30))previewList.ItemHeight=U(30);
        LayoutPreviewCards(width,pageHeight);
        LayoutMuxCards(width,pageHeight);
    }
    void LayoutPreviewButtonRow(int left,int width,int y,int height){
        ActionButton[] buttons={previewOpen,previewRefresh,previewUseOutput};
        int gap=U(8),minTotal=0;var widths=new int[buttons.Length];
        for(int i=0;i<buttons.Length;i++){int measured=TextRenderer.MeasureText(buttons[i].Text,buttons[i].Font).Width;widths[i]=measured+U(12);minTotal+=widths[i];}
        int totalGap=gap*(buttons.Length-1);
        if(minTotal+totalGap>width){gap=Math.Max(0,(width-minTotal)/Math.Max(1,buttons.Length-1));totalGap=gap*(buttons.Length-1);}
        int extra=Math.Max(0,width-minTotal-totalGap),distributed=0;
        for(int i=0;i<buttons.Length;i++){int add=i==buttons.Length-1?extra-distributed:(int)((long)extra*widths[i]/Math.Max(1,minTotal));widths[i]+=add;distributed+=add;}
        int x=left;for(int i=0;i<buttons.Length;i++){buttons[i].SetBounds(x,y,widths[i],height);x+=widths[i]+gap;}
    }
    void PaintPreviewHeader(object sender,PaintEventArgs e){
        int nx,nw,tx,tw,dx,dw,ix;
        previewRows[0].Columns(previewRowsScroll.Width,out nx,out nw,out tx,out tw,out dx,out dw,out ix);
        int h=previewHeader.Height;
        var flags=TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
        UiTheme.Text(e.Graphics,"行号",previewHeader.Font,new Rectangle(nx,0,nw,h),UiTheme.Muted,flags);
        UiTheme.Text(e.Graphics,"起止时间",previewHeader.Font,new Rectangle(tx,0,tw,h),UiTheme.Muted,flags);
        UiTheme.Text(e.Graphics,"时长",previewHeader.Font,new Rectangle(dx,0,dw,h),UiTheme.Muted,flags);
        UiTheme.Text(e.Graphics,"字幕位图（点击放大）",previewHeader.Font,new Rectangle(ix,0,Math.Max(1,previewHeader.Width-ix),h),UiTheme.Muted,flags);
        using(var pen=new Pen(UiTheme.Line))e.Graphics.DrawLine(pen,0,h-1,previewHeader.Width,h-1);
    }
    void LayoutPreviewCards(int width,int height){
        int pad=U(16),gap=U(12);
        int filesWidth=Math.Min(U(320),Math.Max(U(286),width/3));
        previewFilesCard.SetBounds(0,0,filesWidth,height);
        previewCard.SetBounds(filesWidth+gap,0,width-filesWidth-gap,height);
        int leftWidth=filesWidth-2*pad,rightX=pad,rightWidth=previewCard.Width-2*pad;
        int y=U(14);
        previewLeftTitle.SetBounds(pad,y,leftWidth,U(28));y+=U(28)+U(10);
        int buttonWidth=PreferredButtonWidth("选择目录",84,24),rowHeight=U(36);
        previewDirShell.SetBounds(pad,y,Math.Max(U(80),leftWidth-buttonWidth-U(8)),rowHeight);
        previewBrowse.SetBounds(pad+leftWidth-buttonWidth,y,buttonWidth,rowHeight);y+=rowHeight+U(8);
        LayoutPreviewButtonRow(pad,leftWidth,y,rowHeight);y+=rowHeight+U(10);
        previewSearchShell.SetBounds(pad,y,leftWidth,U(36));y+=U(36)+U(10);
        int listTop=y,rightY=U(14),titleWidth=U(92);
        previewSectionTitle.SetBounds(rightX,rightY,titleWidth,U(28));
        rightY+=U(28)+U(6);
        int rightEdge=rightX+rightWidth;
        previewJumpButton.SetBounds(rightEdge-U(64),rightY,U(64),rowHeight);rightEdge-=U(64)+U(6);
        previewJumpUnit.SetBounds(rightEdge-U(18),rightY,U(18),rowHeight);rightEdge-=U(18)+U(4);
        previewJumpShell.SetBounds(rightEdge-U(68),rightY,U(68),rowHeight);rightEdge-=U(68)+U(6);
        previewJumpLabel.SetBounds(rightEdge-U(34),rightY,U(34),rowHeight);
        previewInfo.SetBounds(rightX,rightY,Math.Max(1,previewJumpLabel.Left-rightX-U(8)),rowHeight);

        int pagerY=height-U(12)-rowHeight,x=rightX,space=U(6);
        previewPagerLine.SetBounds(1,pagerY-U(10),previewCard.Width-2,1);
        previewFirst.SetBounds(x,pagerY,U(56),rowHeight);x=previewFirst.Right+space;
        previewPrev.SetBounds(x,pagerY,U(72),rowHeight);x=previewPrev.Right+space;
        previewPageLabel.SetBounds(x,pagerY,U(96),rowHeight);x=previewPageLabel.Right+space;
        previewNext.SetBounds(x,pagerY,U(72),rowHeight);x=previewNext.Right+space;
        previewLast.SetBounds(x,pagerY,U(56),rowHeight);x=previewLast.Right+space;
        previewRange.SetBounds(x,pagerY,Math.Max(1,rightX+rightWidth-x),rowHeight);
        previewRange.Visible=previewRange.Width>=U(190);

        int inset=U(5),rowsTop=rightY+rowHeight+U(10),rowHeightItem=U(82),rowGap=U(2);
        previewFilesFrame.Radius=previewRowsFrame.Radius=U(9);
        previewFilesFrame.SetBounds(pad,listTop,leftWidth,Math.Max(1,height-listTop-pad));
        previewList.SetBounds(inset,inset,leftWidth-2*inset,Math.Max(1,previewFilesFrame.Height-2*inset));
        previewRowsFrame.SetBounds(pad,rowsTop,rightWidth,Math.Max(1,previewPagerLine.Top-U(10)-rowsTop));
        previewHeader.SetBounds(inset,inset,rightWidth-2*inset,U(30));
        previewRowsScroll.SetBounds(inset,previewHeader.Bottom,rightWidth-2*inset,Math.Max(1,previewRowsFrame.Height-previewHeader.Bottom-inset));
        int visible=previewCues==null?0:Math.Max(0,Math.Min(previewRows.Length,previewCues.Length-previewPageIndex*20));
        int contentHeight=Math.Max(0,visible*(rowHeightItem+rowGap)-rowGap);
        int rowWidth=contentHeight>previewRowsScroll.Height?previewRowsScroll.UsableWidth:previewRowsScroll.Width;
        previewRowsScroll.Configure(rowWidth,Math.Max(previewRowsScroll.Height,contentHeight));
        previewEmpty.Visible=visible==0&&!previewLoading;
        previewEmpty.SetBounds(0,0,rowWidth,Math.Min(U(96),previewRowsScroll.Height));
        for(int i=0;i<visible;i++)previewRows[i].SetBounds(0,i*(rowHeightItem+rowGap),rowWidth,rowHeightItem);
    }
    void LayoutMuxCards(int width,int height){
        int gap=U(12),leftWidth=Math.Min(U(372),Math.Max(U(300),width/3));
        int rightWidth=width-leftWidth-gap;
        int leftX=0,rightX=leftX+leftWidth+gap;
        muxLeftCard.SetBounds(leftX,0,leftWidth,height);muxRightCard.SetBounds(rightX,0,rightWidth,height);
        LayoutMuxLeftCard(leftWidth,height);LayoutMuxRightCard(rightWidth,height);
    }
    void LayoutMuxLeftCard(int width,int height){
        int pad=U(16),gap=U(10),line=U(26);
        muxLeftTitle.SetBounds(pad,U(14),Math.Max(U(60),width-pad*2),line);
        int scrollTop=U(14)+line+gap,scrollHeight=Math.Max(U(60),height-scrollTop-pad);
        muxLeftScroll.SetBounds(pad,scrollTop,Math.Max(U(80),width-pad*2),scrollHeight);
        int contentWidth=Math.Max(U(80),muxLeftScroll.Width);
        int needed=LayoutMuxLeft(contentWidth);
        if(needed>scrollHeight){
            contentWidth=Math.Max(U(80),muxLeftScroll.UsableWidth);
            needed=LayoutMuxLeft(contentWidth);
        }
        muxLeftScroll.Configure(contentWidth,Math.Max(scrollHeight,needed));
    }
    int LayoutMuxLeft(int width){
        int gap=U(10),tight=U(4),controlHeight=FieldHeight(muxLeftPanel),fieldHeight=MuxFieldHeight(muxLeftPanel),y=0;
        muxVideoField.SetBounds(0,y,width,fieldHeight);y+=fieldHeight+gap;
        muxSupField.SetBounds(0,y,width,fieldHeight);y+=fieldHeight+gap;
        muxScanButton.SetBounds(0,y,width,controlHeight);y+=controlHeight+gap;
        muxLanguageField.SetBounds(0,y,width,fieldHeight);y+=fieldHeight+gap;
        if(muxCustomField.Visible){muxCustomField.SetBounds(0,y,width,fieldHeight);y+=fieldHeight+gap;}
        muxOutputField.SetBounds(0,y,width,fieldHeight);y+=fieldHeight;
        if(muxOutputHint.Visible){y+=tight;muxOutputHint.SetBounds(0,y,width,U(18));y+=U(18);}
        y+=gap;
        muxOverwrite.SetBounds(0,y,width,U(26));y+=U(26);
        if(muxOverwriteWarning.Visible){y+=tight;muxOverwriteWarning.SetBounds(0,y,width,U(20));y+=U(20);}
        if(muxToolField.Visible){y+=gap;muxToolField.SetBounds(0,y,width,fieldHeight);y+=fieldHeight;}
        if(muxToolWarning.Visible){y+=tight;muxToolWarning.SetBounds(0,y,width,U(20));y+=U(20);}
        return y;
    }
    void LayoutMuxRightCard(int width,int height){
        int pad=U(16),inner=Math.Max(U(120),width-pad*2),y=U(14),line=U(26);
        int countWidth=Math.Max(U(104),TextRenderer.MeasureText(muxCount.Text,muxCount.Font).Width+U(24));
        countWidth=Math.Min(Math.Max(U(104),inner/2),countWidth);
        muxRightTitle.SetBounds(pad,y,Math.Max(U(60),inner-countWidth-U(10)),line);
        muxCount.SetBounds(pad+inner-countWidth,y,countWidth,line);
        y+=line+U(10);
        int toolbar=U(36),submitWidth=U(124),cancelWidth=U(82);
        muxSubmitButton.SetBounds(pad+inner-submitWidth,y,submitWidth,toolbar);
        muxCancelButton.SetBounds(muxSubmitButton.Left-U(8)-cancelWidth,y,cancelWidth,toolbar);
        muxSelectAll.SetBounds(pad,y,Math.Min(U(96),Math.Max(U(72),muxCancelButton.Left-pad-U(8))),toolbar);
        y+=toolbar+U(10);
        muxProgress.SetBounds(pad,y,inner,U(8));y+=U(8)+U(6);
        muxStatus.SetBounds(pad,y,inner,U(24));y+=U(24)+U(4);
        if(muxNotice.Visible){
            int textWidth=Math.Max(U(80),inner-U(30));
            int noticeHeight=Math.Max(U(40),TextRenderer.MeasureText(muxNotice.Text,muxNotice.Font,new Size(textWidth,U(600)),TextFormatFlags.WordBreak).Height+U(18));
            int maxNotice=Math.Max(U(40),height-y-pad-U(60));
            if(noticeHeight>maxNotice)noticeHeight=maxNotice;
            muxNotice.SetBounds(pad,y,inner,noticeHeight);y+=noticeHeight+U(8);
        }else y+=U(4);
        int rowsTop=y,rowsHeight=Math.Max(U(60),height-rowsTop-pad);
        muxRowsScroll.SetBounds(pad,rowsTop,inner,rowsHeight);
        int rowHeight=U(54),rowsTotal=muxRows.Count*rowHeight;
        bool overflow=rowsTotal>rowsHeight+1;
        int rowWidth=overflow?Math.Max(U(80),muxRowsScroll.UsableWidth):inner;
        int contentHeight=Math.Max(rowsHeight,rowsTotal);
        if(muxRows.Count==0){
            muxEmpty.Visible=true;muxEmpty.SetBounds(0,0,rowWidth,contentHeight);
        }else{
            muxEmpty.Visible=false;
            for(int i=0;i<muxRows.Count;i++){var row=muxRows[i];row.Panel.SetBounds(0,i*rowHeight,rowWidth,rowHeight);LayoutMuxRow(row,rowWidth,rowHeight);}
        }
        muxRowsScroll.Configure(rowWidth,contentHeight);
    }
}
}
