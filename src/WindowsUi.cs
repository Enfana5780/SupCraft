using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace StandaloneAssRocket {
enum UiIcon { None,Sliders,Eye,Box,GitHub,Moon,Sun }
static class UiIcons {
    public static void Draw(Graphics g,UiIcon icon,Rectangle bounds,Color color,float stroke){
        if(icon==UiIcon.None||bounds.Width<=0||bounds.Height<=0)return;
        var state=g.Save();
        float size=Math.Min(bounds.Width,bounds.Height);
        g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.TranslateTransform(bounds.X+(bounds.Width-size)/2F,bounds.Y+(bounds.Height-size)/2F);
        g.ScaleTransform(size/16F,size/16F);
        using(var pen=new Pen(color,stroke)){pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
            if(icon==UiIcon.Sliders){
                float[] ys={4F,8F,12F},xs={6.2F,9.8F,4.8F};
                for(int i=0;i<ys.Length;i++){
                    g.DrawLine(pen,2F,ys[i],14F,ys[i]);
                    using(var brush=new SolidBrush(color))g.FillEllipse(brush,xs[i]-2.1F,ys[i]-2.1F,4.2F,4.2F);
                }
            }else if(icon==UiIcon.Eye){
                using(var path=new GraphicsPath()){
                    path.AddBezier(1.8F,8F,4.4F,3.9F,11.6F,3.9F,14.2F,8F);
                    path.AddBezier(14.2F,8F,11.6F,12.1F,4.4F,12.1F,1.8F,8F);
                    g.DrawPath(pen,path);
                }
                g.DrawEllipse(pen,5.9F,5.9F,4.2F,4.2F);
                using(var brush=new SolidBrush(color))g.FillEllipse(brush,7F,7F,2F,2F);
            }else if(icon==UiIcon.Box){
                using(var path=new GraphicsPath()){
                    path.AddPolygon(new[]{new PointF(8F,1.9F),new PointF(14F,5.2F),new PointF(8F,8.5F),new PointF(2F,5.2F)});
                    g.DrawPath(pen,path);
                }
                g.DrawLines(pen,new[]{new PointF(2F,5.2F),new PointF(2F,10.8F),new PointF(8F,14.1F),new PointF(14F,10.8F),new PointF(14F,5.2F)});
                g.DrawLine(pen,8F,8.5F,8F,14.1F);
            }else if(icon==UiIcon.GitHub){
                using(var mark=new GraphicsPath()){
                    mark.StartFigure();
                    mark.AddBezier(8F,0F,3.58F,0F,0F,3.58F,0F,8F);
                    mark.AddBezier(0F,8F,0F,11.54F,2.29F,14.53F,5.47F,15.59F);
                    mark.AddBezier(5.47F,15.59F,5.87F,15.66F,6.02F,15.42F,6.02F,15.21F);
                    mark.AddBezier(6.02F,15.21F,6.02F,15.02F,6.01F,14.39F,6.01F,13.72F);
                    mark.AddBezier(6.01F,13.72F,4F,14.09F,3.48F,13.23F,3.32F,12.78F);
                    mark.AddBezier(3.32F,12.78F,3.23F,12.55F,2.84F,11.84F,2.5F,11.65F);
                    mark.AddBezier(2.5F,11.65F,2.22F,11.5F,1.82F,11.13F,2.49F,11.12F);
                    mark.AddBezier(2.49F,11.12F,3.12F,11.11F,3.57F,11.7F,3.72F,11.94F);
                    mark.AddBezier(3.72F,11.94F,4.44F,13.15F,5.59F,12.81F,6.05F,12.6F);
                    mark.AddBezier(6.05F,12.6F,6.12F,12.08F,6.33F,11.73F,6.56F,11.53F);
                    mark.AddBezier(6.56F,11.53F,4.78F,11.33F,2.92F,10.64F,2.92F,7.58F);
                    mark.AddBezier(2.92F,7.58F,2.92F,6.71F,3.23F,5.99F,3.74F,5.43F);
                    mark.AddBezier(3.74F,5.43F,3.66F,5.23F,3.38F,4.41F,3.82F,3.31F);
                    mark.AddBezier(3.82F,3.31F,3.82F,3.31F,4.49F,3.1F,6.02F,4.13F);
                    mark.AddBezier(6.02F,4.13F,6.66F,3.95F,7.34F,3.86F,8.02F,3.86F);
                    mark.AddBezier(8.02F,3.86F,8.7F,3.86F,9.38F,3.95F,10.02F,4.13F);
                    mark.AddBezier(10.02F,4.13F,11.55F,3.09F,12.22F,3.31F,12.22F,3.31F);
                    mark.AddBezier(12.22F,3.31F,12.66F,4.41F,12.38F,5.23F,12.3F,5.43F);
                    mark.AddBezier(12.3F,5.43F,12.81F,5.99F,13.12F,6.7F,13.12F,7.58F);
                    mark.AddBezier(13.12F,7.58F,13.12F,10.65F,11.25F,11.33F,9.47F,11.53F);
                    mark.AddBezier(9.47F,11.53F,9.76F,11.78F,10.01F,12.26F,10.01F,13.01F);
                    mark.AddBezier(10.01F,13.01F,10.01F,14.08F,10F,14.94F,10F,15.21F);
                    mark.AddBezier(10F,15.21F,10F,15.42F,10.15F,15.67F,10.55F,15.59F);
                    mark.AddBezier(10.55F,15.59F,13.798F,14.493F,15.999F,11.428F,16F,8F);
                    mark.AddBezier(16F,8F,16F,3.58F,12.42F,0F,8F,0F);
                    mark.CloseFigure();
                    using(var brush=new SolidBrush(color))g.FillPath(brush,mark);
                }
            }else if(icon==UiIcon.Moon){
                using(var path=new GraphicsPath()){
                    path.AddArc(2F,2F,12F,12F,45F,270F);
                    path.AddBezier(12.24F,3.76F,8.4F,5.3F,8.4F,10.7F,12.24F,12.24F);
                    path.CloseFigure();g.DrawPath(pen,path);
                }
            }else if(icon==UiIcon.Sun){
                g.DrawEllipse(pen,5.1F,5.1F,5.8F,5.8F);
                for(int i=0;i<8;i++){
                    double angle=i*Math.PI/4;float c=(float)Math.Cos(angle),s=(float)Math.Sin(angle);
                    g.DrawLine(pen,8F+c*4.8F,8F+s*4.8F,8F+c*6.9F,8F+s*6.9F);
                }
            }
        }
        g.Restore(state);
    }
}

static partial class UiTheme {
    public static readonly Font BaseFont=MakeFont(12F,FontStyle.Regular),SmallFont=MakeFont(11F,FontStyle.Regular),LabelFont=MakeFont(12F,FontStyle.Regular);
    public static readonly Font CardTitleFont=MakeFont(15.5F,FontStyle.Bold),SectionFont=MakeFont(13F,FontStyle.Bold),ButtonFont=MakeFont(13F,FontStyle.Bold),NavFont=MakeFont(14F,FontStyle.Bold);
    public static readonly Font CheckFont=MakeFont(12F,FontStyle.Regular),TableFont=MakeFont(12F,FontStyle.Regular),TableHeaderFont=MakeFont(11F,FontStyle.Bold);
    public static readonly Font MonoFont=new Font("Consolas",12F,FontStyle.Regular,GraphicsUnit.Pixel);
    public const int FieldInlineWidth=240;
    public static int Pixels(Control control,int value){var window=control.FindForm();var form=window as MainForm;var dialog=window as FontDialog;float scale=form!=null?form.UiScale:dialog!=null?dialog.UiScale:1F;return Math.Max(value==0?0:1,(int)Math.Round(value*scale));}
    public static Font MakeFont(float size,FontStyle style){return new Font("Microsoft YaHei UI",size,style,GraphicsUnit.Pixel);}
    public static GraphicsPath Round(Rectangle rect,int radius){
        var path=new GraphicsPath();
        int d=radius*2;
        if(d<=0||rect.Width<=0||rect.Height<=0){path.AddRectangle(rect);return path;}
        d=Math.Min(d,Math.Min(rect.Width,rect.Height));
        path.AddArc(rect.X,rect.Y,d,d,180,90);path.AddArc(rect.Right-d,rect.Y,d,d,270,90);path.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);path.AddArc(rect.X,rect.Bottom-d,d,d,90,90);path.CloseFigure();return path;
    }
    public static void Fill(Graphics g,Rectangle rect,int radius,Color color){if(rect.Width<=0||rect.Height<=0)return;using(var path=Round(rect,radius))using(var brush=new SolidBrush(color))g.FillPath(brush,path);}
    public static void Stroke(Graphics g,Rectangle rect,int radius,Color color,float width){if(rect.Width<=0||rect.Height<=0)return;using(var path=Round(rect,radius))using(var pen=new Pen(color,width))g.DrawPath(pen,path);}
    const TextFormatFlags CaptionFlags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
    public static int CaptionWidth(string text,Font font){
        return String.IsNullOrEmpty(text)?0:TextRenderer.MeasureText(text,font,Size.Empty,CaptionFlags).Width;
    }
    // Use the same unpadded metrics for measurement and painting. Center the
    // entire icon/caption pair and keep the reserved space symmetric.
    public static void DrawCaption(Graphics g,Control host,string text,Font font,Color color,UiIcon icon,int iconSize,int gap){
        int available=Math.Max(0,host.Width-2*Pixels(host,5));
        if(icon==UiIcon.None)iconSize=0;
        if(iconSize==0||String.IsNullOrEmpty(text))gap=0;
        int textWidth=iconSize==0?available:Math.Min(CaptionWidth(text,font),Math.Max(0,available-iconSize-gap));
        int x=(host.Width-iconSize-gap-textWidth)/2;
        if(iconSize>0){
            UiIcons.Draw(g,icon,new Rectangle(x,(host.Height-iconSize)/2,iconSize,iconSize),color,1.35f);
            x+=iconSize+gap;
        }
        if(textWidth<=0||String.IsNullOrEmpty(text))return;
        var bounds=new Rectangle(x,0,textWidth,host.Height);
        TextRenderer.DrawText(g,text,font,bounds,color,CaptionFlags|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
    }
    public static void Chevron(Graphics g,float cx,float cy,float half,bool up,Color color){
        float dy=half*(up?-0.5f:0.5f);
        using(var pen=new Pen(color,Math.Max(1.4f,half*.32f))){
            pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
            g.DrawLines(pen,new[]{new PointF(cx-half,cy-dy),new PointF(cx,cy+dy),new PointF(cx+half,cy-dy)});
        }
    }
    public static void Text(Graphics g,string text,Font font,Rectangle rect,Color color,TextFormatFlags flags){TextRenderer.DrawText(g,text,font,rect,color,flags|TextFormatFlags.NoPadding);}
}

sealed class Surface:Panel {
    int P(int value){return UiTheme.Pixels(this,value);}

    bool dragging;
    public Surface(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);BackColor=UiTheme.Background;}
    public bool Dragging{get{return dragging;}set{if(dragging==value)return;dragging=value;Invalidate();}}
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        var rect=new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
        using(var fill=new SolidBrush(UiTheme.Surface))using(var path=UiTheme.Round(rect,P(12)))e.Graphics.FillPath(fill,path);
        using(var pen=new Pen(dragging?UiTheme.Accent:UiTheme.Line,dragging?1.6f:1f))using(var path=UiTheme.Round(rect,P(12)))e.Graphics.DrawPath(pen,path);
        if(dragging)using(var glow=new Pen(Color.FromArgb(55,UiTheme.Accent),3f))using(var path=UiTheme.Round(Rectangle.Inflate(rect,-2,-2),P(10)))e.Graphics.DrawPath(glow,path);
    }
}

sealed class ActionButton:Button {
    int P(int value){return UiTheme.Pixels(this,value);}

    public bool Primary,Soft,IconOnly;
    public UiIcon Icon=UiIcon.None;
    bool hover,pressed;
    public ActionButton(){
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;BackColor=UiTheme.Surface;Font=UiTheme.ButtonFont;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;pressed=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left){pressed=true;Invalidate();}base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e){pressed=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnEnabledChanged(EventArgs e){Invalidate();base.OnEnabledChanged(e);}
    protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
    protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(BackColor);
        var rect=new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));int radius=P(8);Color fill,border,fore;
        if(!Enabled){fill=UiTheme.InputDisabled;border=UiTheme.DisabledBorder;fore=UiTheme.Faint;}
        else if(Primary){fill=pressed?UiTheme.PrimaryActive:hover?UiTheme.PrimaryHover:UiTheme.Accent;border=fill;fore=Color.White;}
        else if(Soft){fill=pressed?UiTheme.AccentSoftPressed:hover?UiTheme.AccentSoftHover:UiTheme.AccentSoft;border=hover||pressed?UiTheme.AccentLine:UiTheme.AccentSoft;fore=UiTheme.AccentDeep;}
        else{fill=pressed?UiTheme.AccentSoft:hover?UiTheme.Hover:UiTheme.Surface;border=hover||pressed?UiTheme.ControlHover:UiTheme.ControlLine;fore=hover||pressed?UiTheme.Ink:UiTheme.Body;}
        using(var brush=new SolidBrush(fill))using(var path=UiTheme.Round(rect,radius))g.FillPath(brush,path);
        using(var pen=new Pen(border,1f))using(var path=UiTheme.Round(rect,radius))g.DrawPath(pen,path);
        UiTheme.DrawCaption(g,this,IconOnly?"":Text,Font,fore,Icon,IconOnly?P(18):P(16),P(6));
        if(Focused&&ShowFocusCues&&Enabled)using(var pen=new Pen(Primary?Color.White:UiTheme.Accent,1.8f))using(var path=UiTheme.Round(Rectangle.Inflate(rect,-P(3),-P(3)),Math.Max(1,radius-P(2))))g.DrawPath(pen,path);
    }
}

sealed class BrandMark:Control {
    int P(int value){return UiTheme.Pixels(this,value);}

    public BrandMark(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);BackColor=UiTheme.Background;}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(BackColor);
        var host=FindForm();
        if(host!=null&&host.Icon!=null){
            int size=Math.Min(P(32),Math.Min(Width,Height)),left=(Width-size)/2,top=(Height-size)/2;
            if(size>0){
                g.DrawIcon(host.Icon,new Rectangle(left,top,size,size));
                return;
            }
        }
        var rect=new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
        using(var brush=new LinearGradientBrush(new Rectangle(0,0,Width,Height),Color.FromArgb(43,99,234),Color.FromArgb(32,89,230),55f))using(var path=UiTheme.Round(rect,P(9)))g.FillPath(brush,path);
        using(var pen=new Pen(Color.FromArgb(58,255,255,255),1f))using(var path=UiTheme.Round(rect,P(9)))g.DrawPath(pen,path);
        using(var brush=new SolidBrush(Color.FromArgb(248,255,255,255))){
            int left=P(11),top=P(10),w=Width-P(22);
            using(var p=UiTheme.Round(new Rectangle(left,top,w,P(3)),P(1)))g.FillPath(brush,p);
            using(var p=UiTheme.Round(new Rectangle(left,top+P(6),(int)(w*.72),P(3)),P(1)))g.FillPath(brush,p);
            using(var p=UiTheme.Round(new Rectangle(left,top+P(12),(int)(w*.44),P(3)),P(1)))g.FillPath(brush,p);
        }
    }
}

sealed class UiCheckBox:CheckBox {
    int P(int value){return UiTheme.Pixels(this,value);}

    bool hover;
    public UiCheckBox(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);Cursor=Cursors.Hand;BackColor=UiTheme.Surface;Font=UiTheme.CheckFont;}
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnEnabledChanged(EventArgs e){Invalidate();base.OnEnabledChanged(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        bool hasText=!String.IsNullOrEmpty(Text);
        int size=Math.Min(P(16),Math.Min(Width,Height)-2);
        if(size<2)return;
        int slot=hasText?Math.Min(Width,P(24)):Width;
        var box=new Rectangle((slot-size)/2,(Height-size)/2,size-1,size-1);
        var fill=Checked?(!Enabled?UiTheme.CheckDisabled:hover?UiTheme.AccentDeep:UiTheme.Accent)
                        :(!Enabled?UiTheme.InputDisabled:UiTheme.Surface);
        UiTheme.Fill(g,box,P(5),fill);
        if(Checked){
            float cx=box.X+box.Width*.5f,cy=box.Y+box.Height*.5f;
            float dx=size*.27f,dy=size*.20f;
            using(var pen=new Pen(Enabled?Color.White:UiTheme.Surface,size*.12f)){
                pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                g.DrawLines(pen,new[]{new PointF(cx-dx,cy-size*.015f),new PointF(cx-size*.085f,cy+dy),new PointF(cx+dx,cy-dy)});
            }
        }else UiTheme.Stroke(g,box,P(5),!Enabled?UiTheme.DisabledBorder:hover?UiTheme.AccentLine:UiTheme.CheckBorder,Math.Max(1f,size*.06f));
        int textX=slot+P(5);
        var textRect=new Rectangle(textX,0,Math.Max(0,Width-textX),Height);
        if(hasText)UiTheme.Text(g,Text,Font,textRect,!Enabled?UiTheme.Faint:UiTheme.Body,TextFormatFlags.Left|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        if(Focused&&ShowFocusCues&&Enabled)
            UiTheme.Stroke(g,Rectangle.Inflate(ClientRectangle,-P(1),-P(1)),P(5),Color.FromArgb(150,UiTheme.Accent),1f);
    }
}

sealed class CanvasNumeric:CleanNumeric {
    public CanvasNumeric(){Increment=4;}
    protected override void ValidateEditText(){int value;if(int.TryParse(Text,out value)&&value>=Minimum&&value<=Maximum)base.ValidateEditText();}
    public override void UpButton(){Nudge(true);}
    public override void DownButton(){Nudge(false);}
    void Nudge(bool up){long value;bool parsed=long.TryParse(Text,out value);if(!parsed)value=(long)Value;value=Math.Max((long)Minimum,Math.Min((long)Maximum,value));long next=up?(value/4+1)*4:((value+3)/4-1)*4;Value=Math.Max(Minimum,Math.Min(Maximum,next));}
}

sealed class UiSelect:Control {
    int P(int value){return UiTheme.Pixels(this,value);}

    readonly List<object> values=new List<object>();readonly ItemList items;int selectedIndex=-1;bool hover;SelectPopup popup;
    public UiSelect(){
        items=new ItemList(this);SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
        BackColor=UiTheme.Surface;ForeColor=UiTheme.Ink;Font=UiTheme.BaseFont;Cursor=Cursors.Hand;TabStop=true;Height=36;AccessibleRole=AccessibleRole.ComboBox;
    }
    public ItemList Items{get{return items;}}
    internal List<object> Values{get{return values;}}
    internal SelectPopup Popup{get{return popup;}}
    public int SelectedIndex{
        get{return selectedIndex;}
        set{
            int index=values.Count==0?-1:Math.Max(-1,Math.Min(values.Count-1,value));
            if(index==selectedIndex)return;
            selectedIndex=index;Text=index<0?"":ItemText(values[index]);Invalidate();
            var handler=SelectedIndexChanged;if(handler!=null)handler(this,EventArgs.Empty);
        }
    }
    public object SelectedItem{get{return selectedIndex>=0&&selectedIndex<values.Count?values[selectedIndex]:null;}}
    public event EventHandler SelectedIndexChanged;
    public static string ItemText(object item){return item==null?"":item.ToString();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        var rect=new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
        using(var brush=new SolidBrush(!Enabled?UiTheme.InputDisabled:hover?UiTheme.InputFocus:UiTheme.Input))using(var path=UiTheme.Round(rect,P(8)))g.FillPath(brush,path);
        UiTheme.Text(g,Text,Font,new Rectangle(P(12),0,Math.Max(P(10),Width-P(42)),Height),!Enabled?UiTheme.Faint:UiTheme.Ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        UiTheme.Chevron(g,Width-P(17)-.5f,(Height-1)*.5f,P(4),false,!Enabled?UiTheme.Faint:hover?UiTheme.Body:UiTheme.Muted);
        Color border=!Enabled?UiTheme.DisabledBorder:Focused||popup!=null?UiTheme.Accent:hover?UiTheme.ControlHover:UiTheme.ControlLine;
        if(Focused||popup!=null)using(var glow=new Pen(Color.FromArgb(34,UiTheme.Accent),3f))using(var path=UiTheme.Round(Rectangle.Inflate(rect,-1,-1),P(7)))g.DrawPath(glow,path);
        using(var pen=new Pen(border,Focused||popup!=null?1.6f:1f))using(var path=UiTheme.Round(rect,P(8)))g.DrawPath(pen,path);
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
    protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
    protected override void OnEnabledChanged(EventArgs e){if(!Enabled&&popup!=null)popup.Close();Invalidate();base.OnEnabledChanged(e);}
    protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left&&Enabled)Open();base.OnMouseDown(e);}
    protected override bool IsInputKey(Keys keyData){return keyData==Keys.Up||keyData==Keys.Down||keyData==Keys.Enter||keyData==Keys.Space||base.IsInputKey(keyData);}
    protected override void OnKeyDown(KeyEventArgs e){
        if(e.Alt&&e.KeyCode==Keys.Down){Open();e.Handled=true;}
        else if(e.KeyCode==Keys.Down&&values.Count>0){SelectedIndex=Math.Min(values.Count-1,selectedIndex+1);e.Handled=true;}
        else if(e.KeyCode==Keys.Up&&values.Count>0){SelectedIndex=Math.Max(0,selectedIndex-1);e.Handled=true;}
        else if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space||e.KeyCode==Keys.F4){Open();e.Handled=true;}
        base.OnKeyDown(e);
    }
    internal void Open(){
        if(!Enabled||values.Count==0||popup!=null)return;
        var host=FindForm();if(host==null)return;
        popup=new SelectPopup(this);popup.Show(host);popup.Activate();Invalidate();
    }
    internal void PopupClosed(){popup=null;Invalidate();if(!IsDisposed&&IsHandleCreated&&CanFocus)Focus();}
}
sealed class ItemList:IEnumerable {
    readonly UiSelect owner;
    internal ItemList(UiSelect owner){this.owner=owner;}
    public int Count{get{return owner.Values.Count;}}
    public object this[int index]{get{return owner.Values[index];}}
    public void Add(object item){owner.Values.Add(item);owner.Invalidate();}
    public void AddRange(object[] source){owner.Values.AddRange(source);owner.Invalidate();}
    public void Clear(){owner.Values.Clear();owner.SelectedIndex=-1;owner.Text="";owner.Invalidate();}
    public IEnumerator GetEnumerator(){return owner.Values.GetEnumerator();}
}
sealed class SelectPopup:Form {
    readonly UiSelect owner;int hover,top;int RowHeight{get{return UiTheme.Pixels(owner,40);}}int Pad{get{return UiTheme.Pixels(owner,6);}}
    int VisibleRows{get{return Math.Max(1,Math.Min(owner.Values.Count,8));}}
    int P(int value){return UiTheme.Pixels(owner,value);}
    public SelectPopup(UiSelect owner){
        this.owner=owner;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;BackColor=UiTheme.Surface;DoubleBuffered=true;KeyPreview=true;MinimizeBox=false;MaximizeBox=false;Font=owner.Font;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        int rows=Math.Min(owner.Values.Count,8),width=Math.Max(owner.Width,UiTheme.Pixels(owner,220));
        var area=Screen.FromControl(owner).WorkingArea;var origin=owner.PointToScreen(new Point(0,owner.Height+P(4)));
        int height=rows*RowHeight+Pad*2;
        if(origin.Y+height>area.Bottom)origin.Y=owner.PointToScreen(Point.Empty).Y-height-P(4);
        Bounds=new Rectangle(Math.Max(area.Left,Math.Min(origin.X,area.Right-width)),Math.Max(area.Top,origin.Y),width,height);hover=owner.SelectedIndex;
        if(hover>=rows)top=Math.Min(hover-rows+1,Math.Max(0,owner.Values.Count-rows));
        Deactivate+=(s,e)=>Close();FormClosed+=(s,e)=>owner.PopupClosed();
    }
    void EnsureVisible(int index){
        int rows=VisibleRows;
        if(index<top)top=index;else if(index>=top+rows)top=index-rows+1;
        top=Math.Max(0,Math.Min(Math.Max(0,owner.Values.Count-rows),top));
    }
    protected override void OnShown(EventArgs e){base.OnShown(e);UpdateRegion();Activate();}
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);UpdateRegion();}
    void UpdateRegion(){if(Width<=0||Height<=0)return;using(var path=UiTheme.Round(new Rectangle(0,0,Width,Height),10))Region=new Region(path);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(UiTheme.Surface);g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var brush=new SolidBrush(UiTheme.Surface))using(var path=UiTheme.Round(new Rectangle(0,0,Width-1,Height-1),10))g.FillPath(brush,path);
        int rows=VisibleRows;
        for(int i=0;i<rows;i++){
            int index=top+i;if(index>=owner.Values.Count)break;
            var row=new Rectangle(Pad,Pad+i*RowHeight,Math.Max(10,Width-Pad*2),RowHeight-2);bool active=index==hover;bool selected=index==owner.SelectedIndex;
            if(active||selected){using(var brush=new SolidBrush(UiTheme.AccentSoft))using(var path=UiTheme.Round(row,7))g.FillPath(brush,path);}
            if(selected)using(var brush=new SolidBrush(UiTheme.Accent))using(var path=UiTheme.Round(new Rectangle(row.X+P(4),row.Top+P(9),P(3),row.Height-2*P(9)),P(1)))g.FillPath(brush,path);
            UiTheme.Text(g,UiSelect.ItemText(owner.Values[index]),Font,new Rectangle(row.X+P(15),row.Y,Math.Max(P(10),row.Width-P(24)),row.Height),selected?UiTheme.AccentDeep:active?UiTheme.Ink:UiTheme.Body,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
        using(var pen=new Pen(UiTheme.ControlLine,1f))using(var path=UiTheme.Round(new Rectangle(0,0,Width-1,Height-1),10))g.DrawPath(pen,path);
    }
    protected override void OnMouseMove(MouseEventArgs e){
        int row=(e.Y-Pad)/RowHeight,rows=VisibleRows;int index=row>=0&&row<rows&&top+row<owner.Values.Count?top+row:-1;
        if(index!=hover){hover=index;Invalidate();}base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e){hover=owner.SelectedIndex;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseClick(MouseEventArgs e){
        int row=(e.Y-Pad)/RowHeight;int index=row>=0&&row<VisibleRows?top+row:-1;
        if(index>=0&&index<owner.Values.Count){owner.SelectedIndex=index;Close();}base.OnMouseClick(e);
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        int rows=VisibleRows;if(owner.Values.Count>rows){top=Math.Max(0,Math.Min(owner.Values.Count-rows,top+(e.Delta<0?1:-1)));if(hover<top)hover=top;else if(hover>=top+rows)hover=top+rows-1;Invalidate();}
        base.OnMouseWheel(e);
    }
    protected override void OnKeyDown(KeyEventArgs e){
        int count=owner.Values.Count;
        if(e.KeyCode==Keys.Down&&count>0){hover=Math.Min(count-1,hover+1);EnsureVisible(hover);Invalidate();e.Handled=true;}
        else if(e.KeyCode==Keys.Up&&count>0){hover=Math.Max(0,hover-1);EnsureVisible(hover);Invalidate();e.Handled=true;}
        else if(e.KeyCode==Keys.Enter){if(hover>=0&&hover<count){owner.SelectedIndex=hover;Close();}e.Handled=true;}
        else if(e.KeyCode==Keys.Escape){Close();e.Handled=true;}
        base.OnKeyDown(e);
    }
}

sealed class SectionTitle:Label {
    int P(int value){return UiTheme.Pixels(this,value);}

    public bool Secondary=false;
    public SectionTitle(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);BackColor=UiTheme.Surface;Font=UiTheme.CardTitleFont;ForeColor=UiTheme.Ink;AutoSize=false;}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        Color bar=Secondary?UiTheme.SecondaryBar:UiTheme.Accent;
        int top=Math.Max(0,(Height-P(15))/2);
        UiTheme.Fill(g,new Rectangle(0,top,P(2),P(15)),P(1),bar);
        UiTheme.Text(g,Text,Font,new Rectangle(P(12),0,Math.Max(0,Width-P(12)),Height),Secondary?UiTheme.SecondaryInk:UiTheme.Ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
    }
}

sealed class PillLabel:Label {
    int P(int value){return UiTheme.Pixels(this,value);}

    public bool RightAligned,LeadingDot;
    public PillLabel(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);BackColor=UiTheme.Surface;Font=UiTheme.SmallFont;ForeColor=UiTheme.Muted;AutoSize=false;}
    protected override void OnTextChanged(EventArgs e){base.OnTextChanged(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        int dot=LeadingDot?P(12):0,pad=P(10);
        int w=Math.Min(Width,UiTheme.CaptionWidth(Text,Font)+2*pad+dot),h=Math.Min(Height,P(24));
        if(w<=1||h<=1)return;
        int x=RightAligned?Width-w:0,y=(Height-h)/2;
        var rect=new Rectangle(x,y,w-1,h-1);
        UiTheme.Fill(g,rect,P(12),UiTheme.PillFill);
        UiTheme.Stroke(g,rect,P(12),UiTheme.PillLine,1f);
        if(LeadingDot)using(var brush=new SolidBrush(UiTheme.Accent))g.FillEllipse(brush,x+pad,y+(h-P(4))/2,P(4),P(4));
        UiTheme.Text(g,Text,Font,new Rectangle(x+dot,y,Math.Max(0,w-dot),h),UiTheme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
    }
}

sealed class NoticeLabel:Label {
    int P(int value){return UiTheme.Pixels(this,value);}

    bool error;
    public bool IsError{get{return error;}set{if(error==value)return;error=value;Invalidate();}}
    public NoticeLabel(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);BackColor=UiTheme.Surface;Font=UiTheme.SmallFont;ForeColor=UiTheme.Warning;AutoSize=false;}
    protected override void OnTextChanged(EventArgs e){base.OnTextChanged(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        var rect=new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
        using(var brush=new SolidBrush(error?UiTheme.DangerSoft:UiTheme.WarningSoft))using(var path=UiTheme.Round(rect,P(10)))g.FillPath(brush,path);
        using(var pen=new Pen(error?UiTheme.DangerLine:UiTheme.WarningLine,1f))using(var path=UiTheme.Round(rect,P(10)))g.DrawPath(pen,path);
        using(var pen=new Pen(error?UiTheme.Danger:UiTheme.Warning,2f)){pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round;g.DrawLine(pen,1,P(12),1,Math.Max(P(13),Height-P(12)));}
        UiTheme.Text(g,Text,Font,new Rectangle(P(15),P(8),Math.Max(0,Width-P(27)),Math.Max(0,Height-P(16))),error?UiTheme.Danger:UiTheme.Warning,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
    }
}

sealed class InputShell:Panel {
    int P(int value){return UiTheme.Pixels(this,value);}

    bool invalid;
    public bool Invalid{get{return invalid;}set{if(invalid==value)return;invalid=value;Invalidate();}}
    readonly Control inner;readonly NumericUpDown numeric;bool hover,focus,upHover,downHover;
    public InputShell(Control control){
        inner=control;numeric=control as NumericUpDown;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        BackColor=UiTheme.Surface;Controls.Add(inner);inner.BackColor=UiTheme.Input;inner.ForeColor=UiTheme.Ink;
        if(numeric!=null){numeric.TextAlign=HorizontalAlignment.Right;foreach(Control child in numeric.Controls)if(child.GetType().Name.IndexOf("UpDownButtons",StringComparison.Ordinal)>=0)child.Visible=false;}
        inner.Enter+=(s,e)=>{focus=true;SyncBackground();Invalidate();};inner.Leave+=(s,e)=>{focus=false;SyncBackground();Invalidate();};
        inner.MouseEnter+=(s,e)=>{hover=true;Invalidate();};inner.MouseLeave+=(s,e)=>{hover=false;Invalidate();};
        inner.EnabledChanged+=(s,e)=>{SyncBackground();Invalidate();};Click+=(s,e)=>{if(inner.CanFocus)inner.Focus();};
    }
    public Control Inner{get{return inner;}}
    internal void RefreshAppearance(){SyncBackground();inner.ForeColor=UiTheme.Ink;Invalidate(true);}
    Color FieldBackground{get{return Enabled&&inner.Enabled?(focus?UiTheme.InputFocus:UiTheme.Input):UiTheme.InputDisabled;}}
    void SyncBackground(){if(inner==null)return;ApplyBackground(inner,FieldBackground);}
    static void ApplyBackground(Control control,Color color){
        if(control.BackColor!=color)control.BackColor=color;
        // NumericUpDown contains a separate native edit window. It must share
        // the shell's disabled/focused background instead of drawing a rectangle.
        foreach(Control child in control.Controls)if(child is TextBoxBase)ApplyBackground(child,color);
    }
    protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);SyncBackground();Invalidate();}
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;upHover=false;downHover=false;Cursor=Cursors.Default;Invalidate();base.OnMouseLeave(e);}
    protected override void OnLayout(LayoutEventArgs e){
        base.OnLayout(e);if(inner==null)return;
        int padX=numeric!=null?P(8):P(11),reserved=numeric!=null?P(30):0;
        int height=inner.PreferredSize.Height;
        if(height<=0||height>Height-2)height=Math.Max(P(12),Height-P(12));
        height=Math.Min(height,Math.Max(P(12),Height-2));
        inner.SetBounds(padX,(Height-height)/2,Math.Max(P(10),Width-padX*2-reserved),height);
    }
    protected override void OnPaint(PaintEventArgs e){
        SyncBackground();base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        var rect=new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));bool on=Enabled&&inner.Enabled;
        Color fill=FieldBackground;
        using(var brush=new SolidBrush(fill))using(var path=UiTheme.Round(rect,P(8)))g.FillPath(brush,path);
        Color border=!on?UiTheme.DisabledBorder:invalid?UiTheme.Danger:focus?UiTheme.Accent:hover?UiTheme.ControlHover:UiTheme.ControlLine;
        if(focus)using(var glow=new Pen(Color.FromArgb(34,UiTheme.Accent),3f))using(var path=UiTheme.Round(Rectangle.Inflate(rect,-1,-1),P(7)))g.DrawPath(glow,path);
        using(var pen=new Pen(border,focus?1.6f:1f))using(var path=UiTheme.Round(rect,P(8)))g.DrawPath(pen,path);
        if(numeric!=null){
            float x=Width-P(15)-.5f,cy=(Height-1)*.5f;
            decimal current;bool parsed=decimal.TryParse(numeric.Text,out current);bool canUp=on&&parsed&&current<numeric.Maximum,canDown=on&&parsed&&current>numeric.Minimum;
            UiTheme.Chevron(g,x,cy-P(6),P(4),true,!canUp?UiTheme.Faint:upHover?UiTheme.Accent:UiTheme.Muted);
            UiTheme.Chevron(g,x,cy+P(6),P(4),false,!canDown?UiTheme.Faint:downHover?UiTheme.Accent:UiTheme.Muted);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(numeric!=null&&Enabled&&numeric.Enabled){bool up=e.X>=Width-P(30)&&e.Y<Height/2,down=e.X>=Width-P(30)&&e.Y>=Height/2;Cursor=e.X>=Width-P(30)?Cursors.Hand:Cursors.Default;if(up!=upHover||down!=downHover){upHover=up;downHover=down;Invalidate();}}
        base.OnMouseMove(e);
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(numeric!=null&&Enabled&&numeric.Enabled&&e.Button==MouseButtons.Left&&e.X>=Width-P(30)){if(e.Y<Height/2)numeric.UpButton();else numeric.DownButton();numeric.Focus();upHover=false;downHover=false;Invalidate();return;}
        base.OnMouseDown(e);
    }
}

sealed class WellPanel:Panel {
    public Color FillColor=UiTheme.LogBackground;public Color BorderColor=UiTheme.LineSoft;public int Radius=10;
    public WellPanel(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);BackColor=UiTheme.Surface;}
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        var rect=new Rectangle(0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
        using(var brush=new SolidBrush(FillColor))using(var path=UiTheme.Round(rect,Radius))g.FillPath(brush,path);
        using(var pen=new Pen(BorderColor,1f))using(var path=UiTheme.Round(rect,Radius))g.DrawPath(pen,path);
    }
}

sealed class ScrollHost:Panel {
    int P(int value){return UiTheme.Pixels(this,value);}

    readonly WheelFilter filter;int offset;bool hover,drag;int dragStartY,dragStartOffset;bool wasScroll;
    public readonly Panel Content;
    public ScrollHost(){
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);BackColor=UiTheme.Surface;
        Content=new Panel{BackColor=UiTheme.Surface};Controls.Add(Content);filter=new WheelFilter(this);
    }
    public int UsableWidth{get{return Math.Max(P(120),Width-P(12));}}
    internal int Offset{get{return offset;}}
    internal int MaxOffset{get{return Math.Max(0,Content.Height-Height);}}
    bool Scrollable{get{return Content.Height>Height+1;}}
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);Application.AddMessageFilter(filter);}
    protected override void OnHandleDestroyed(EventArgs e){Application.RemoveMessageFilter(filter);base.OnHandleDestroyed(e);}
    public void Configure(int width,int height){
        if(offset>Math.Max(0,height-Height))offset=Math.Max(0,height-Height);
        Content.SetBounds(0,-offset,Math.Max(P(60),width),Math.Max(1,height));
        bool now=Scrollable;if(now!=wasScroll){wasScroll=now;Refresh();}else Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);if(!Scrollable)return;var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pen=new Pen(UiTheme.LineSoft,1f))g.DrawLine(pen,Width-P(6),P(8),Width-P(6),Height-P(8));
        var rect=ThumbRect();using(var brush=new SolidBrush(hover||drag?UiTheme.ScrollHover:UiTheme.ScrollThumb))using(var path=UiTheme.Round(rect,3))g.FillPath(brush,path);
    }
    Rectangle ThumbRect(){
        int track=Math.Max(P(20),Height-P(8));
        int thumbHeight=Scrollable?(int)((double)Height*Height/Math.Max(Height,Content.Height)):track;
        thumbHeight=Math.Max(P(34),Math.Min(track,thumbHeight));int max=MaxOffset,span=Math.Max(0,track-thumbHeight),y=P(4)+(max<=0||span==0?0:(int)((double)offset*span/max));
        return new Rectangle(Math.Max(0,Width-P(9)),y,P(6),thumbHeight);
    }
    internal void ScrollBy(int delta){SetOffset(offset+delta);}
    internal void SetOffset(int value){int next=Math.Max(0,Math.Min(MaxOffset,value));if(next==offset)return;offset=next;Content.Top=-offset;Invalidate();}
    protected override void OnMouseMove(MouseEventArgs e){
        bool over=e.X>=Width-P(12);Cursor=over?Cursors.Hand:Cursors.Default;if(over!=hover){hover=over;Invalidate();}
        if(drag&&Scrollable){
            int track=Math.Max(P(20),Height-P(8)),thumbHeight=Math.Max(P(34),Math.Min(track,(int)((double)Height*Height/Math.Max(Height,Content.Height)))),span=Math.Max(1,track-thumbHeight);
            SetOffset(dragStartOffset+(int)((e.Y-dragStartY)*(double)MaxOffset/span));
        }
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){
        if(e.Button==MouseButtons.Left&&e.X>=Width-P(12)&&Scrollable){
            var rect=ThumbRect();if(rect.Contains(e.Location)){drag=true;dragStartY=e.Y;dragStartOffset=offset;Capture=true;Invalidate();}
            else ScrollBy(e.Y<rect.Top?-Height:Height);
        }
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e){if(drag){drag=false;Capture=false;Invalidate();}base.OnMouseUp(e);}
}
sealed class WheelFilter:IMessageFilter {
    readonly ScrollHost host;
    public WheelFilter(ScrollHost host){this.host=host;}
    public bool PreFilterMessage(ref Message m){
        if(m.Msg!=0x020A||!host.IsHandleCreated||!host.Visible||!host.Enabled)return false;
        // A dropdown or modal dialog may cover the list underneath it.
        var target=Control.FromChildHandle(m.HWnd);
        if(target==null||target.FindForm()!=host.FindForm())return false;
        var point=new Point((short)m.LParam.ToInt64(),(short)(m.LParam.ToInt64()>>16));
        if(!host.RectangleToScreen(host.ClientRectangle).Contains(point))return false;
        int delta=(short)((long)m.WParam>>16);
        host.ScrollBy((int)Math.Round(-delta*UiTheme.Pixels(host,80)/120.0));return true;
    }
}

sealed class UiProgress:Control {
    int P(int value){return UiTheme.Pixels(this,value);}

    int value;ProgressBarStyle style=ProgressBarStyle.Blocks;
    public UiProgress(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);BackColor=UiTheme.Background;TabStop=false;}
    public int Value{get{return value;}set{int v=Math.Max(0,Math.Min(100,value));if(v==this.value)return;this.value=v;Invalidate();}}
    public ProgressBarStyle Style{get{return style;}set{if(style==value)return;style=value;Invalidate();}}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        int h=P(4),y=Math.Max(0,(Height-h)/2),w=Math.Max(1,Width-1);
        UiTheme.Fill(g,new Rectangle(0,y,w,h),2,UiTheme.ProgressTrack);
        if(value>0){
            int fill=Math.Max(P(4),(int)(w*value/100.0));
            using(var brush=new LinearGradientBrush(new Rectangle(0,0,Math.Max(2,w),Math.Max(2,h+1)),Color.FromArgb(96,140,250),UiTheme.Accent,0f))using(var path=UiTheme.Round(new Rectangle(0,y,Math.Min(w,fill),h),2))g.FillPath(brush,path);
        }
    }
}

sealed class UiListView:ListView {
    [DllImport("user32.dll")] static extern bool ShowScrollBar(IntPtr hWnd,int wBar,bool bShow);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window,int message,IntPtr wp,IntPtr lp);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out GridRect rect);
    [StructLayout(LayoutKind.Sequential)]struct GridRect {public int Left,Top,Right,Bottom;}
    public UiListView(){SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);DoubleBuffered=true;}
    public void HideHorizontalScrollBar(){if(IsHandleCreated)ShowScrollBar(Handle,0,false);}
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);HideHorizontalScrollBar();Invalidate();}
    void DrawBackgroundGrid(Graphics graphics){
        if(View!=View.Details||Columns.Count==0||ClientSize.Width<2||ClientSize.Height<2)return;
        var header=SendMessage(Handle,0x101F,IntPtr.Zero,IntPtr.Zero);GridRect bounds;int top=0;
        if(header!=IntPtr.Zero&&GetWindowRect(header,out bounds))top=Math.Max(1,PointToClient(new Point(bounds.Left,bounds.Bottom)).Y);
        int rowHeight=SmallImageList==null?Font.Height+8:SmallImageList.ImageSize.Height+2,first=top;
        if(Items.Count>0){var item=TopItem;if(item!=null){var row=item.Bounds;rowHeight=Math.Max(1,row.Height);first=row.Top;}}
        rowHeight=Math.Max(1,rowHeight);
        var state=graphics.Save();graphics.SetClip(ClientRectangle);
        int width=ClientSize.Width,height=ClientSize.Height;
        using(var pen=new Pen(UiTheme.Line,1F)){
            int x=0;foreach(ColumnHeader column in Columns){x+=column.Width;if(x>=width-1)break;graphics.DrawLine(pen,x-1,top,x-1,height-1);}
            for(int y=first+rowHeight-1;y<height-1;y+=rowHeight)if(y>=top)graphics.DrawLine(pen,0,y,width-1,y);
        }
        graphics.Restore(state);
    }
    protected override void WndProc(ref Message message){
        base.WndProc(ref message);
        // Native ListView only draws item rows. Extend the grid through empty
        // space too, including the printing path used by accessibility/previews.
        if(message.Msg==0xF&&IsHandleCreated){using(var graphics=Graphics.FromHwnd(Handle))DrawBackgroundGrid(graphics);}
        else if((message.Msg==0x317||message.Msg==0x318)&&message.WParam!=IntPtr.Zero){using(var graphics=Graphics.FromHdc(message.WParam))DrawBackgroundGrid(graphics);}
    }
}
sealed class UiLogBox:TextBox {
    public event EventHandler ViewportChanged;
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr window,int msg,IntPtr wp,IntPtr lp);
    public int FirstLine{get{return IsHandleCreated?SendMessage(Handle,0xCE,IntPtr.Zero,IntPtr.Zero).ToInt32():0;}}
    public int LineCount{get{return IsHandleCreated?SendMessage(Handle,0xBA,IntPtr.Zero,IntPtr.Zero).ToInt32():1;}}
    public int VisibleLines{get{return Math.Max(1,ClientSize.Height/Math.Max(1,Font.Height));}}
    public void ScrollLines(int lines){if(IsHandleCreated)SendMessage(Handle,0xB6,IntPtr.Zero,new IntPtr(lines));}
    protected override void WndProc(ref Message m){base.WndProc(ref m);if(m.Msg==0x115||m.Msg==0x20A||m.Msg==0x101||m.Msg==0xC2||m.Msg==0xB6||m.Msg==0xB7){var changed=ViewportChanged;if(changed!=null)changed(this,EventArgs.Empty);}}
}
sealed class LogScrollBar:Control {
    int P(int value){return UiTheme.Pixels(this,value);}

    readonly UiLogBox box;bool dragging;int startY,startLine;
    public LogScrollBar(UiLogBox box){this.box=box;TabStop=false;Cursor=Cursors.Hand;BackColor=UiTheme.LogBackground;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);box.ViewportChanged+=(s,e)=>Invalidate();box.TextChanged+=(s,e)=>Invalidate();box.Resize+=(s,e)=>Invalidate();}
    int Maximum{get{return Math.Max(0,box.LineCount-box.VisibleLines);}}
    Rectangle Thumb{get{int height=Math.Max(24,(int)((long)Height*box.VisibleLines/Math.Max(1,box.LineCount)));height=Math.Min(Height,height);int top=Maximum==0?0:(int)((long)Math.Min(Maximum,box.FirstLine)*(Height-height)/Maximum);return new Rectangle(1,top,Math.Max(2,Width-2),height);}}
    protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(BackColor);if(Maximum==0)return;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;UiTheme.Fill(e.Graphics,Thumb,3,UiTheme.ScrollThumb);}
    protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left&&Maximum>0){if(Thumb.Contains(e.Location)){dragging=true;startY=e.Y;startLine=box.FirstLine;Capture=true;}else box.ScrollLines(e.Y<Thumb.Top?-box.VisibleLines:box.VisibleLines);}base.OnMouseDown(e);}
    protected override void OnMouseMove(MouseEventArgs e){if(dragging){int next=startLine+(int)((long)(e.Y-startY)*Maximum/Math.Max(1,Height-Thumb.Height));next=Math.Max(0,Math.Min(Maximum,next));box.ScrollLines(next-box.FirstLine);}base.OnMouseMove(e);}
    protected override void OnMouseUp(MouseEventArgs e){dragging=false;Capture=false;base.OnMouseUp(e);}
}

sealed partial class MainForm {
    readonly Label elapsedLabel=new Label();
    readonly PillLabel canvasSummary=new PillLabel(),taskCount=new PillLabel();
    readonly NoticeLabel resolutionWarning=new NoticeLabel(),customValidation=new NoticeLabel{IsError=true};
    bool customCanvasInvalid;
    readonly Stopwatch batchClock=new Stopwatch();
    readonly System.Windows.Forms.Timer elapsedTimer=new System.Windows.Forms.Timer();
    Surface filesCard,settingsCard,logsCard;
    Panel headerPanel,statusPanel,settingsContent,settingsActions,directoryPanel,optionsPanel,modernPanel;
    ScrollHost settingsViewport;
    Control engineField,resolutionRow,outputRow,brightnessRow;
    InputShell outputShell,languageShell,fontDirectoryShell,dimShell,customWidthShell,customHeightShell;
    WellPanel logWell,queueFrame;
    int hotRow=-1;
    bool uiReady,layingOut;
    static Label UiLabel(string text,bool muted){return new Label{Text=text,AutoSize=false,ForeColor=muted?UiTheme.Muted:UiTheme.Body,TextAlign=ContentAlignment.MiddleLeft,BackColor=UiTheme.Surface,Font=UiTheme.BaseFont};}
    static ActionButton UiButton(string text,Action action,bool primary){var b=new ActionButton{Text=text,Primary=primary};b.Click+=(s,e)=>action();return b;}
    static int FieldHeight(Control control){return UiTheme.Pixels(control,36);}
    static Panel Field(string caption,Control control){
        var p=new Panel{BackColor=UiTheme.Surface};control.AccessibleName=caption;var shell=control as InputShell;if(shell!=null)shell.Inner.AccessibleName=caption;var label=UiLabel(caption,false);label.Font=UiTheme.LabelFont;p.Controls.Add(label);p.Controls.Add(control);
        p.Layout+=(s,e)=>{
            Func<int,int> u=n=>UiTheme.Pixels(p,n);int labelHeight=Math.Max(u(22),label.Font.Height+u(4));
            if(p.Width>=u(UiTheme.FieldInlineWidth)){
                int labelWidth=u(76);
                label.SetBounds(0,0,labelWidth,p.Height);int h=Math.Min(FieldHeight(control),Math.Max(u(12),p.Height));
                control.SetBounds(labelWidth+u(2),Math.Max(0,(p.Height-h)/2),Math.Max(u(24),p.Width-labelWidth-u(2)),h);
            }else{label.SetBounds(0,0,p.Width,labelHeight);control.SetBounds(0,labelHeight+u(4),p.Width,Math.Max(u(36),p.Height-labelHeight-u(4)));}
        };return p;
    }
    static Panel Pair(Control left,Control right){var p=new Panel{BackColor=UiTheme.Surface};p.Controls.Add(left);p.Controls.Add(right);p.Layout+=(s,e)=>{int gap=UiTheme.Pixels(p,16),width=Math.Max(0,(p.Width-gap)/2);left.SetBounds(0,0,width,p.Height);right.SetBounds(width+gap,0,Math.Max(0,p.Width-width-gap),p.Height);};return p;}
    InputShell Shell(TextBox box){box.BorderStyle=BorderStyle.None;return new InputShell(box);}
    InputShell Shell(NumericUpDown box){box.BorderStyle=BorderStyle.None;return new InputShell(box);}
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")]static extern IntPtr SetEditHint(IntPtr window,int message,IntPtr unused,string text);
    void BuildInterface(){
        SuspendLayout();AutoScaleMode=AutoScaleMode.None;Text="SupCraft · ASS → SUP / BDN v"+typeof(MainForm).Assembly.GetName().Version.ToString(typeof(MainForm).Assembly.GetName().Version.Build==0?2:3);Icon=Icon.ExtractAssociatedIcon(typeof(MainForm).Assembly.Location);Size=new Size(1280,840);MinimumSize=new Size(1040,800);StartPosition=FormStartPosition.CenterScreen;Font=UiTheme.BaseFont;ForeColor=UiTheme.Ink;BackColor=UiTheme.Background;AllowDrop=true;DoubleBuffered=true;
        outputShell=Shell(output);languageShell=Shell(language);fontDirectoryShell=Shell(fontDirectory);dimShell=Shell(dim);customWidthShell=Shell(customWidth);customHeightShell=Shell(customHeight);
        headerPanel=new Panel{BackColor=UiTheme.Background};var mark=new BrandMark{Name="brandMark",Bounds=new Rectangle(0,15,34,34)};headerPanel.Controls.Add(mark);
        var brand=UiLabel("SupCraft",false);brand.Name="brandTitle";brand.Font=UiTheme.MakeFont(20F,FontStyle.Bold);brand.BackColor=UiTheme.Background;
        int brandWidth=TextRenderer.MeasureText("SupCraft",brand.Font).Width;brand.SetBounds(44,0,brandWidth+12,64);headerPanel.Controls.Add(brand);
        var divider=new Panel{Name="brandDivider",BackColor=UiTheme.Divider};divider.SetBounds(44+brandWidth+26,23,1,18);headerPanel.Controls.Add(divider);
        var subtitle=UiLabel("ASS → SUP / BDN 字幕转换器",true);subtitle.Name="brandSubtitle";subtitle.Font=UiTheme.MakeFont(12F,FontStyle.Regular);subtitle.BackColor=UiTheme.Background;subtitle.SetBounds(44+brandWidth+42,10,460,44);headerPanel.Controls.Add(subtitle);
        Controls.Add(headerPanel);ConfigureChrome();
        filesCard=new Surface();settingsCard=new Surface();logsCard=new Surface();Controls.Add(filesCard);Controls.Add(settingsCard);Controls.Add(logsCard);
        var filesTitle=new SectionTitle{Text="任务与文件",Name="title"};filesCard.Controls.Add(filesTitle);taskCount.Text="0 个任务";taskCount.RightAligned=true;filesCard.Controls.Add(taskCount);
        var actions=new Panel{BackColor=UiTheme.Surface};fileActionsPanel=actions;var add=UiButton("＋ 添加 ASS",PickInput,true);remove.Text="移除";remove.Click+=(s,e)=>RemoveSelected();clear.Text="清空";clear.Click+=(s,e)=>ClearQueue();fontCheck.Text="字体管理";fontCheck.Click+=(s,e)=>CheckFonts();var fontCheckButton=fontCheck as ActionButton;if(fontCheckButton!=null)fontCheckButton.Soft=true;
        actions.Controls.AddRange(new Control[]{add,remove,clear,fontCheck});actions.Layout+=(s,e)=>{int gap=U(8),available=Math.Max(0,actions.Width-3*gap);var buttons=new[]{add,remove,clear,fontCheck};
            for(int i=0;i<buttons.Length;i++){
                int left=available*i/buttons.Length,right=available*(i+1)/buttons.Length;
                buttons[i].SetBounds(left+i*gap,0,right-left,actions.Height);
            }};filesCard.Controls.Add(actions);
        queue.View=View.Details;queue.FullRowSelect=true;queue.GridLines=false;queue.HideSelection=false;queue.BorderStyle=BorderStyle.None;queue.OwnerDraw=true;queue.BackColor=UiTheme.Surface;queue.ForeColor=UiTheme.Ink;queue.HeaderStyle=ColumnHeaderStyle.Nonclickable;queue.Font=UiTheme.TableFont;queue.Columns.Add("状态",92);queue.Columns.Add("ASS 文件",340);queue.Columns.Add("输出 / 错误",260);var rowImages=new ImageList{ImageSize=new Size(1,34)};rowImages.Images.Add(new Bitmap(1,40));queue.SmallImageList=rowImages;
        queueFrame=new WellPanel{BorderColor=UiTheme.ControlLine,FillColor=UiTheme.Surface,BackColor=UiTheme.Surface,Radius=U(8)};
        queue.DrawColumnHeader+=(s,e)=>{
            using(var brush=new SolidBrush(UiTheme.Surface))e.Graphics.FillRectangle(brush,e.Bounds);
            bool last=e.ColumnIndex==queue.Columns.Count-1;int right=last?queue.ClientSize.Width-1:e.Bounds.Right-1,bottom=e.Bounds.Bottom-1;
            using(var pen=new Pen(UiTheme.Line,1f))e.Graphics.DrawLine(pen,e.Bounds.Left,bottom,right,bottom);
            TextFormatFlags align=e.ColumnIndex==0?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left;int inset=U(e.ColumnIndex==0?6:8);
            UiTheme.Text(e.Graphics,e.Header.Text,ScaleFont(UiTheme.TableHeaderFont),new Rectangle(e.Bounds.X+inset,e.Bounds.Y,Math.Max(U(10),e.Bounds.Width-inset*2),e.Bounds.Height),UiTheme.Muted,align|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        };
        queue.DrawItem+=(s,e)=>{};
        queue.DrawSubItem+=(s,e)=>{
            bool selected=e.Item.Selected;bool hot=!selected&&e.ItemIndex==hotRow;
            using(var brush=new SolidBrush(selected?UiTheme.RowSelected:hot?UiTheme.RowHover:UiTheme.Surface))e.Graphics.FillRectangle(brush,e.Bounds);
            using(var pen=new Pen(selected?UiTheme.AccentLine:UiTheme.LineSoft,1f))e.Graphics.DrawLine(pen,e.Bounds.Left,e.Bounds.Bottom-1,e.Bounds.Right,e.Bounds.Bottom-1);
            string text=e.SubItem.Text;var textRect=new Rectangle(e.Bounds.X+U(8),e.Bounds.Y,Math.Max(U(10),e.Bounds.Width-U(16)),e.Bounds.Height);
            if(e.ColumnIndex==0){
                Color foreground=StatusColor(text),background=StatusBackground(text);
                int pillWidth=Math.Min(Math.Max(U(42),TextRenderer.MeasureText(text,queue.Font).Width+U(20)),Math.Max(U(20),textRect.Width-U(4))),pillHeight=Math.Min(U(24),e.Bounds.Height-U(10));
                var pill=new Rectangle(e.Bounds.X+(e.Bounds.Width-pillWidth)/2,e.Bounds.Y+(e.Bounds.Height-pillHeight)/2,pillWidth,pillHeight);
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var brush=new SolidBrush(background))using(var path=UiTheme.Round(pill,U(11)))e.Graphics.FillPath(brush,path);
                UiTheme.Text(e.Graphics,text,queue.Font,new Rectangle(pill.X+U(8),pill.Y,Math.Max(0,pill.Width-U(16)),pill.Height),foreground,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            }else{
                Color color=e.ColumnIndex==2&&text.Length>0&&e.Item.SubItems[0].Text=="失败"?UiTheme.Danger:UiTheme.Body;
                if(e.ColumnIndex==2&&text.Length==0)color=UiTheme.Faint;
                UiTheme.Text(e.Graphics,text,queue.Font,textRect,color,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            }
        };
        queue.SizeChanged+=(s,e)=>{int available=Math.Max(U(240),queue.ClientSize.Width);queue.Columns[0].Width=U(112);queue.Columns[1].Width=(int)((available-U(112))*.55);queue.Columns[2].Width=Math.Max(U(80),available-U(112)-queue.Columns[1].Width);queue.HideHorizontalScrollBar();queue.Invalidate();};
        queue.DoubleClick+=(s,e)=>ShowSelectedDetails();queue.MouseWheel+=(s,e)=>ClearQueuePathTip();queue.Leave+=(s,e)=>ClearQueuePathTip();
        queue.MouseMove+=(s,e)=>{UpdateQueuePathTip(e.Location);var item=queue.GetItemAt(e.X,e.Y);int index=item==null?-1:item.Index;if(index!=hotRow){hotRow=index;queue.Invalidate();}};
        queue.MouseLeave+=(s,e)=>{ClearQueuePathTip();if(hotRow!=-1){hotRow=-1;queue.Invalidate();}};
        queueFrame.Controls.Add(queue);filesCard.Controls.Add(queueFrame);
        var dragHint=UiLabel("支持拖入多个 ASS 文件",true);dragHint.Name="dragHint";dragHint.Font=UiTheme.SmallFont;filesCard.Controls.Add(dragHint);
        directoryPanel=new Panel{BackColor=UiTheme.Surface};outputBrowse=UiButton("选择目录",PickOutput,false);fontBrowse=UiButton("选择目录",PickFontDirectory,false);var outputLabel=UiLabel("输出目录",false);var fontsLabel=UiLabel("字体目录（可选）",false);outputLabel.Font=UiTheme.LabelFont;fontsLabel.Font=UiTheme.LabelFont;
        directoryPanel.Controls.AddRange(new Control[]{outputLabel,outputShell,outputBrowse,fontsLabel,fontDirectoryShell,fontBrowse});
        directoryPanel.Paint+=(s,e)=>{using(var pen=new Pen(UiTheme.LineSoft,1f))e.Graphics.DrawLine(pen,0,0,directoryPanel.Width,0);};
        directoryPanel.Layout+=(s,e)=>{
            int row=U(36),gap=U(8),top=U(10),labelWidth=Math.Max(U(96),TextRenderer.MeasureText("字体目录（可选）",fontsLabel.Font).Width+U(12)),buttonWidth=PreferredButtonWidth("选择目录",84,24);
            int fieldX=labelWidth+U(10),fieldWidth=Math.Max(U(80),directoryPanel.Width-labelWidth-U(10)-buttonWidth-U(8));
            outputLabel.SetBounds(0,top,labelWidth,row);outputShell.SetBounds(fieldX,top,fieldWidth,row);outputBrowse.SetBounds(directoryPanel.Width-buttonWidth,top,buttonWidth,row);
            fontsLabel.SetBounds(0,top+row+gap,labelWidth,row);fontDirectoryShell.SetBounds(fieldX,top+row+gap,fieldWidth,row);fontBrowse.SetBounds(directoryPanel.Width-buttonWidth,top+row+gap,buttonWidth,row);
        };filesCard.Controls.Add(directoryPanel);
        output.HandleCreated+=(s,e)=>SetEditHint(output.Handle,0x1501,new IntPtr(1),"同源文件（留空：各 ASS 所在目录）");tips.SetToolTip(output,"留空时输出到每个 ASS 所在目录；选择目录后，所有任务统一输出到该目录。");output.AccessibleDescription="留空使用每个 ASS 所在目录";
        var settingsTitle=new SectionTitle{Text="转换设置",Name="title"};settingsCard.Controls.Add(settingsTitle);
        settingsViewport=new ScrollHost();settingsContent=settingsViewport.Content;settingsContent.BackColor=UiTheme.Surface;settingsCard.Controls.Add(settingsViewport);
        foreach(var combo in new[]{engine,resolution,fps,format}){combo.Font=UiTheme.BaseFont;combo.BackColor=UiTheme.Input;combo.ForeColor=UiTheme.Ink;}
        engine.Items.AddRange(new object[]{"AviSynth / avs2bdnxml 2.08","libass / 逐帧加速 / SUPer"});engine.SelectedIndex=1;engine.SelectedIndexChanged+=(s,e)=>UpdateEngineMode();resolution.SelectedIndexChanged+=(s,e)=>UpdateResolutionMode();fps.Items.AddRange(new object[]{"23.976","24","25","29.97","50","59.94"});fps.SelectedIndex=0;format.Items.AddRange(new object[]{"SUP","BDN XML + PNG","SUP + BDN"});format.SelectedIndex=0;format.SelectedIndexChanged+=(s,e)=>UpdateOutputOptions();language.Text="zho";language.Font=output.Font=fontDirectory.Font=dim.Font=customWidth.Font=customHeight.Font=UiTheme.BaseFont;
        engineField=Field("转换核心",engine);resolutionRow=Pair(Field("分辨率",resolution),Field("帧率 (fps)",fps));customWidth.Minimum=customHeight.Minimum=CustomCanvas.Minimum;customWidth.Maximum=customHeight.Maximum=CustomCanvas.Maximum;customWidth.Value=1440;customHeight.Value=3200;customSizeGroup=Pair(Field("宽度 (px)",customWidthShell),Field("高度 (px)",customHeightShell));customSizeGroup.Visible=false;
        customWidth.ValueChanged+=(s,e)=>UpdateCanvasNotice();customHeight.ValueChanged+=(s,e)=>UpdateCanvasNotice();customWidth.TextChanged+=(s,e)=>UpdateCanvasNotice();customHeight.TextChanged+=(s,e)=>UpdateCanvasNotice();customValidation.Visible=false;resolutionWarning.Visible=false;canvasSummary.LeadingDot=true;canvasSummary.Font=UiTheme.SmallFont;
        outputRow=Pair(Field("输出格式",format),Field("语言代码",languageShell));optionsPanel=Pair(new Panel{BackColor=UiTheme.Surface},new Panel{BackColor=UiTheme.Surface});autocrop.Text="自动裁剪";autocrop.Checked=true;palette.Text="调色板 PNG";palette.Checked=true;buffer.Text="PG 缓冲优化";buffer.Checked=true;strict.Text="严格 SUP 写出";
        optionsPanel.Controls[0].Controls.AddRange(new Control[]{autocrop,palette});optionsPanel.Controls[1].Controls.AddRange(new Control[]{buffer,strict});foreach(Control col in optionsPanel.Controls)col.Layout+=(s,e)=>{var c=(Control)s;c.Controls[0].SetBounds(0,U(1),c.Width,U(26));c.Controls[1].SetBounds(0,U(30),c.Width,U(26));};
        hdr.Text="HDR / BT.2020";gpu.Text="GPU 加速 (OpenCL)";modernPanel=new Panel{BackColor=UiTheme.Surface};dim.Minimum=0;dim.Maximum=100;dim.DecimalPlaces=1;dim.Value=33;dim.TextAlign=HorizontalAlignment.Right;brightnessRow=new Panel{BackColor=UiTheme.Surface};var dimLabel=UiLabel("亮度 %",true);dimLabel.Font=UiTheme.SmallFont;brightnessRow.Controls.AddRange(new Control[]{dimLabel,dimShell});brightnessRow.Layout+=(s,e)=>{int caption=U(76);dimLabel.SetBounds(0,0,caption,brightnessRow.Height);dimShell.SetBounds(caption,0,Math.Max(U(42),brightnessRow.Width-caption),brightnessRow.Height);};fastEffects.Text="密集特效逐帧加速（软件播放，文件较大）";
        fastEffects.Checked=true;
        tips.SetToolTip(fastEffects,"自动识别高帧率特效，保留逐帧画面。蓝光制作请关闭。HDR 或 GPU 模式使用 SUPer。");
        gpu.CheckedChanged+=(s,e)=>UpdateOutputOptions();hdr.CheckedChanged+=(s,e)=>UpdateOutputOptions();
        modernPanel.Controls.AddRange(new Control[]{hdr,brightnessRow,gpu,fastEffects});modernPanel.Layout+=(s,e)=>{int width=modernPanel.Width;fastEffects.SetBounds(0,modernPanel.Height-U(28),width,U(28));if(width>=U(520)){int unit=(width-U(20))/3;hdr.SetBounds(0,0,unit,U(36));brightnessRow.SetBounds(unit+U(10),0,unit,U(36));gpu.SetBounds(2*(unit+U(10)),0,width-2*(unit+U(10)),U(36));}else{int half=(width-U(12))/2;hdr.SetBounds(0,0,half,U(26));gpu.SetBounds(half+U(12),0,width-half-U(12),U(26));brightnessRow.SetBounds(0,U(30),width,U(36));}};hdr.CheckedChanged+=(s,e)=>dim.Enabled=cts==null&&hdr.Checked&&engine.SelectedIndex==1;
        settingsContent.Controls.AddRange(new Control[]{engineField,resolutionRow,customSizeGroup,canvasSummary,customValidation,resolutionWarning,outputRow,optionsPanel,modernPanel});        settingsActions=new Panel{BackColor=UiTheme.Surface};settingsActions.Paint+=(s,e)=>{using(var pen=new Pen(UiTheme.LineSoft,1f))e.Graphics.DrawLine(pen,0,0,settingsActions.Width,0);};start.Text="开始批量转换";start.Click+=async(s,e)=>await ConvertAsync();cancel.Text="取消";cancel.Enabled=false;cancel.Click+=(s,e)=>Cancel();settingsActions.Controls.AddRange(new Control[]{start,cancel});settingsActions.Layout+=(s,e)=>{int cancelWidth=U(96),gap=U(12);start.SetBounds(0,U(3),Math.Max(U(40),settingsActions.Width-cancelWidth-gap),Math.Max(U(30),settingsActions.Height-U(6)));cancel.SetBounds(Math.Max(0,settingsActions.Width-cancelWidth),U(3),cancelWidth,Math.Max(U(30),settingsActions.Height-U(6)));};settingsCard.Controls.Add(settingsActions);
        statusPanel=new Panel{BackColor=UiTheme.Surface};progress.BackColor=UiTheme.Surface;status.Text="就绪 · 等待添加 ASS 文件";status.ForeColor=UiTheme.Muted;status.Font=UiTheme.LabelFont;status.AutoEllipsis=true;status.TextAlign=ContentAlignment.MiddleLeft;status.BackColor=UiTheme.Surface;elapsedLabel.ForeColor=UiTheme.Muted;elapsedLabel.Font=UiTheme.SmallFont;elapsedLabel.TextAlign=ContentAlignment.MiddleRight;elapsedLabel.BackColor=UiTheme.Surface;statusPanel.Controls.AddRange(new Control[]{status,progress,elapsedLabel});statusPanel.Paint+=(s,e)=>{
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;string text=status.Text??"";Color tone=text.IndexOf("失败",StringComparison.Ordinal)>=0?UiTheme.Danger:text.IndexOf("取消",StringComparison.Ordinal)>=0?UiTheme.Warning:text.IndexOf("完成",StringComparison.Ordinal)>=0?UiTheme.Success:UiTheme.Accent;
            using(var glow=new SolidBrush(Color.FromArgb(34,tone)))e.Graphics.FillEllipse(glow,0,status.Top+Math.Max(0,(status.Height-U(13))/2),U(10),U(10));
            using(var brush=new SolidBrush(tone))e.Graphics.FillEllipse(brush,U(2),status.Top+Math.Max(0,(status.Height-U(7))/2),U(7),U(7));
        };settingsCard.Controls.Add(statusPanel);status.TextChanged+=(s,e)=>{statusPanel.Invalidate();tips.SetToolTip(status,status.Text);};UpdateElapsed();elapsedTimer.Interval=250;elapsedTimer.Tick+=(s,e)=>UpdateElapsed();
        var logsTitle=new SectionTitle{Text="运行日志",Name="title"};logsCard.Controls.Add(logsTitle);var clearLog=UiButton("清空日志",()=>log.Clear(),false);clearLog.Name="clearLog";logsCard.Controls.Add(clearLog);log.Multiline=true;log.ReadOnly=true;log.WordWrap=true;log.ScrollBars=ScrollBars.None;log.BorderStyle=BorderStyle.None;log.Font=UiTheme.MonoFont;log.BackColor=UiTheme.LogBackground;log.ForeColor=UiTheme.LogText;logWell=new WellPanel();var logScroll=new LogScrollBar((UiLogBox)log);logWell.Controls.AddRange(new Control[]{log,logScroll});logWell.Layout+=(s,e)=>{log.SetBounds(U(12),U(10),Math.Max(U(10),logWell.Width-U(36)),Math.Max(U(10),logWell.Height-U(20)));logScroll.SetBounds(logWell.Width-U(14),U(10),U(8),Math.Max(U(10),logWell.Height-U(20)));};logsCard.Controls.Add(logWell);
        foreach(var button in new[]{remove,clear,fontCheck,start,cancel}){button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=0;button.Cursor=Cursors.Hand;}
        tips.SetToolTip(fontDirectory,"递归读取 TTF / OTF / TTC。兼容模式临时加载，现代模式直接读取。");tips.SetToolTip(customWidth,"64–4096 像素；宽×高须为 4 的倍数。自定义为 Beta 功能。");tips.SetToolTip(customHeight,tips.GetToolTip(customWidth));tips.SetToolTip(autocrop,"裁去透明空白，保留字幕在画布中的位置；兼容模式有效。");tips.SetToolTip(buffer,"分割字幕图形，降低 PGS 缓冲占用；兼容模式有效。");tips.SetToolTip(palette,"对适用的 BDN 输出生成索引 PNG。");tips.SetToolTip(strict,"兼容 SUP 写出时严格检查缓冲和调色板限制。");tips.SetToolTip(gpu,"仅现代 SUP 的相似度计算；设备不可用时行为由上游决定。");
        DragEnter+=(s,e)=>{if(cts==null&&e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effect=DragDropEffects.Copy;filesCard.Dragging=true;}};
        DragLeave+=(s,e)=>{filesCard.Dragging=false;};
        DragDrop+=(s,e)=>{filesCard.Dragging=false;AddFiles(((string[])e.Data.GetData(DataFormats.FileDrop)).Where(x=>x.EndsWith(".ass",StringComparison.OrdinalIgnoreCase)));};
        FormClosing+=(s,e)=>{if(cts!=null||muxRunning){e.Cancel=true;closeAfterBatch=true;if(cts!=null)Cancel();if(muxRunning)CancelMux();}};FormClosed+=(s,e)=>{elapsedTimer.Stop();elapsedTimer.Dispose();batchClock.Stop();rowImages.Dispose();pathTip.Dispose();tips.Dispose();};Disposed+=(s,e)=>{foreach(var font in scaledFonts.Values)font.Dispose();scaledFonts.Clear();};FontChanged+=(s,e)=>LayoutInterface();SizeChanged+=(s,e)=>LayoutInterface();settingsViewport.SizeChanged+=(s,e)=>LayoutSettings();Shown+=(s,e)=>{ApplyUiScale(WindowDpi(),null,true);LayoutInterface();Log("INFO","程序已启动","添加 ASS 文件并设置转换参数后即可开始。",null);};
        BuildMediaPages();
        uiReady=true;UpdateEngineMode();ConfigureAppearance();ResumeLayout(false);LayoutInterface();
    }
    static Color StatusColor(string text){
        if(text=="完成")return UiTheme.Success;if(text=="失败")return UiTheme.Danger;if(text=="已取消")return UiTheme.Warning;if(text=="转换中"||text=="预检")return UiTheme.AccentDeep;return UiTheme.WaitFore;
    }
    static Color StatusBackground(string text){
        if(text=="完成")return UiTheme.SuccessSoft;if(text=="失败")return UiTheme.DangerSoft;if(text=="已取消")return UiTheme.WarningSoft;if(text=="转换中"||text=="预检")return UiTheme.AccentSoft;return UiTheme.WaitBack;
    }
    void LayoutInterface(){
        if(!uiReady||layingOut||applyingUiScale)return;layingOut=true;try{
            int margin=U(12),gap=U(10),header=U(64),statusHeight=U(56),w=Math.Max(U(760),ClientSize.Width-margin*2);
            // Keep the standard settings size unless the monitor cannot fit the minimum window.
            int topHeight=Math.Min(U(552),Math.Max(U(310),ClientSize.Height-header-gap-margin-U(126)));
            int right=Math.Min(U(579),w-gap-U(370)),left=w-gap-right,pad=U(16),line=U(26);
            headerPanel.SetBounds(margin,0,w,header);LayoutChrome();LayoutHeader();
            filesCard.SetBounds(margin,header,left,topHeight);settingsCard.SetBounds(margin+left+gap,header,right,topHeight);
            int logsTop=header+topHeight+gap;
            logsCard.SetBounds(margin,logsTop,w,Math.Max(U(100),ClientSize.Height-logsTop-margin));
            filesCard.Controls["title"].SetBounds(pad,U(14),Math.Max(U(60),left-2*pad-U(110)),line);taskCount.Text=queue.Items.Count+" 个任务";taskCount.SetBounds(left-pad-U(104),U(14),U(104),line);
            fileActionsPanel.SetBounds(pad,U(14)+line+U(10),left-2*pad,U(36));
            int dirs=U(100);directoryPanel.SetBounds(pad,topHeight-pad-dirs,left-2*pad,dirs);
            var dragHint=filesCard.Controls["dragHint"];dragHint.SetBounds(pad,directoryPanel.Top-U(26),left-2*pad,U(20));
            int tableTop=fileActionsPanel.Bottom+U(10),queueHeight=Math.Max(U(40),dragHint.Top-tableTop-U(6));queueFrame.Radius=U(8);queueFrame.SetBounds(pad,tableTop,left-2*pad,queueHeight);queue.SetBounds(U(3),U(3),Math.Max(U(10),queueFrame.Width-U(6)),Math.Max(U(10),queueFrame.Height-U(6)));
            settingsCard.Controls["title"].SetBounds(pad,U(14),right-2*pad,line);
            settingsActions.SetBounds(pad,topHeight-pad-U(42),right-2*pad,U(42));
            statusPanel.SetBounds(pad,settingsActions.Top-U(12)-statusHeight,right-2*pad,statusHeight);
            int viewportTop=U(14)+line+U(10);settingsViewport.SetBounds(pad,viewportTop,right-2*pad,Math.Max(U(60),statusPanel.Top-U(12)-viewportTop));LayoutSettings();
            int timeWidth=Math.Max(U(140),TextRenderer.MeasureText("已运行 000:00:00",elapsedLabel.Font).Width+U(10));
            status.SetBounds(U(20),U(3),Math.Max(U(100),statusPanel.Width-timeWidth-U(26)),U(26));elapsedLabel.SetBounds(statusPanel.Width-timeWidth-U(4),U(3),timeWidth,U(26));progress.SetBounds(0,U(38),statusPanel.Width,U(8));
            int logTop=U(8)+U(36)+U(8);logsCard.Controls["title"].SetBounds(pad,U(8),Math.Max(U(80),w-2*pad-U(112)),U(36));logsCard.Controls["clearLog"].SetBounds(w-pad-U(104),U(8),U(104),U(36));logWell.SetBounds(pad,logTop,w-2*pad,Math.Max(U(40),logsCard.Height-logTop-pad));
            LayoutMediaPages(margin,header,w);
        }finally{layingOut=false;}
    }
    void LayoutSettings(){
        if(!uiReady||settingsViewport==null||applyingUiScale)return;
        int width=Math.Max(U(200),settingsViewport.UsableWidth),row=Math.Max(U(36),Font.Height+U(14)),gap=U(6),labelHeight=Math.Max(U(22),ScaleFont(UiTheme.LabelFont).Height+U(4)),stackHeight=labelHeight+U(4)+row;
        bool pairInline=(width-U(16))/2>=U(UiTheme.FieldInlineWidth);int pairHeight=pairInline?row:stackHeight,fieldHeight=width>=U(UiTheme.FieldInlineWidth)?row:stackHeight,y=0;
        engineField.SetBounds(0,y,width,fieldHeight);y+=fieldHeight+gap;
        resolutionRow.SetBounds(0,y,width,pairHeight);y+=pairHeight+U(4);
        customSizeGroup.SetBounds(0,y,width,pairHeight);if(customSizeGroup.Visible)y+=pairHeight+U(4);
        canvasSummary.Visible=!IsCustomResolution();if(canvasSummary.Visible){canvasSummary.SetBounds(0,y,width,U(24));y+=U(26);}
        if(customValidation.Visible){int h=Math.Max(U(44),TextRenderer.MeasureText(customValidation.Text,customValidation.Font,new Size(Math.Max(U(80),width-U(30)),U(600)),TextFormatFlags.WordBreak).Height+U(18));customValidation.SetBounds(0,y+U(2),width,h);y=customValidation.Bottom+gap;}
        if(resolutionWarning.Visible){int h=Math.Max(U(44),TextRenderer.MeasureText(resolutionWarning.Text,resolutionWarning.Font,new Size(Math.Max(U(80),width-U(30)),U(600)),TextFormatFlags.WordBreak).Height+U(18));resolutionWarning.SetBounds(0,y+U(2),width,h);y=resolutionWarning.Bottom+gap;}else y+=gap-U(2);
        outputRow.SetBounds(0,y,width,pairHeight);y+=pairHeight+U(10);
        optionsPanel.SetBounds(0,y,width,U(56));if(engine.SelectedIndex==0)y+=U(60);
        int modernHeight=width>=U(520)?U(70):U(100);modernPanel.SetBounds(0,y,width,modernHeight);if(engine.SelectedIndex==1)y+=modernHeight+U(4);
        settingsViewport.Configure(width,y);
    }
    bool TryReadCustomCanvas(out int width,out int height,out string error){
        width=0;height=0;error="";
        if(!int.TryParse(customWidth.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out width)||!int.TryParse(customHeight.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out height)){error="请输入完整的整数宽度和高度。";return false;}
        if(width<CustomCanvas.Minimum||width>CustomCanvas.Maximum||height<CustomCanvas.Minimum||height>CustomCanvas.Maximum){error="宽度和高度须在 64–4096 像素之间。";return false;}
        if(width%4!=0||height%4!=0){string which=width%4!=0&&height%4!=0?"宽度和高度":width%4!=0?"宽度":"高度";error=which+"必须为 4 的倍数。\r\n当前输入："+width+" × "+height+"；请调整后再转换。";return false;}
        return true;
    }
    void UpdateCanvasNotice(){
        if(!uiReady)return;int w=0,h=0;string error="";bool custom=IsCustomResolution();customCanvasInvalid=custom&&!TryReadCustomCanvas(out w,out h,out error);
        if(!custom){var wh=Resolution();w=wh[0];h=wh[1];}canvasSummary.Text=w+" × "+h+" 像素";
        customValidation.Text=error;customValidation.Visible=customCanvasInvalid;
        int width,height;customWidthShell.Invalid=custom&&( !int.TryParse(customWidth.Text,out width)||width<64||width>4096||width%4!=0);customHeightShell.Invalid=custom&&(!int.TryParse(customHeight.Text,out height)||height<64||height>4096||height%4!=0);
        resolutionWarning.Text="非蓝光标准尺寸 · 软件播放用\r\n请确认目标播放器或制作工具支持该画布。";resolutionWarning.Visible=IsNonStandardCanvas();start.Enabled=cts==null&&!customCanvasInvalid;LayoutSettings();
    }
    static string FormatElapsed(TimeSpan time){return ((long)time.TotalHours).ToString("00",CultureInfo.InvariantCulture)+":"+time.Minutes.ToString("00",CultureInfo.InvariantCulture)+":"+time.Seconds.ToString("00",CultureInfo.InvariantCulture);}
    void UpdateElapsed(){elapsedLabel.Text="已运行 "+FormatElapsed(batchClock.Elapsed);}
    void StartElapsed(){batchClock.Restart();UpdateElapsed();elapsedTimer.Start();}
    void StopElapsed(){batchClock.Stop();elapsedTimer.Stop();UpdateElapsed();}
    internal void SelectPreviewResolution(bool custom){engine.SelectedIndex=0;resolution.SelectedIndex=custom?4:3;}
    internal void SelectInvalidPreview(){engine.SelectedIndex=0;resolution.SelectedIndex=4;customWidth.Text="1441";UpdateCanvasNotice();}
}
}
