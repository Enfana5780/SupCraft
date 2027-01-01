using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Threading;

namespace StandaloneAssRocket {
sealed partial class MainForm {
    static void Verify(bool value,string description){
        if(!value)throw new Exception(description);
    }
    static void WaitFor(Func<bool> ready,string operation){
        DateTime limit=DateTime.UtcNow.AddSeconds(15);
        do{
            Application.DoEvents();
            if(ready())return;
            Thread.Sleep(10);
        }while(DateTime.UtcNow<limit);
        throw new Exception("Timeout: "+operation);
    }
    void CaptureMedia(string file){
        Application.DoEvents();
        using(var bitmap=new Bitmap(Width,Height)){
            DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));
            bitmap.Save(file,System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static void CheckMediaBounds(Control panel){
        foreach(Control c in panel.Controls){
            if(!c.Visible)continue;
            if(!(panel is ScrollHost))Verify(panel.ClientRectangle.Contains(c.Bounds),c.GetType()+" "+c.Bounds+" outside "+panel.GetType()+" "+panel.ClientRectangle);
            if(c is Panel && !(c is InputShell))CheckMediaBounds(c);
        }
    }
    static void CheckPreviewInset(Control frame,Control child){
        Verify(frame!=null&&child!=null,"Preview frame missing");
        Verify(child.Parent==frame,"Preview frame parent "+child.GetType().Name);
        Verify(child.Width>0&&child.Height>0&&child.Left>0&&child.Top>0&&child.Right<frame.ClientSize.Width&&child.Bottom<frame.ClientSize.Height,
            "Preview frame inset "+child.GetType().Name+" "+child.Bounds+" in "+frame.ClientSize);
    }
    void CheckPreviewFrames(){
        Verify(previewFilesFrame!=null&&previewRowsFrame!=null,"Preview frames");
        Verify(previewFilesFrame.Parent==previewFilesCard&&previewRowsFrame.Parent==previewCard,"Preview frame cards");
        Verify(previewFilesFrame.Left>0&&previewFilesFrame.Top>0&&previewFilesFrame.Right<previewFilesCard.ClientSize.Width&&previewFilesFrame.Bottom<previewFilesCard.ClientSize.Height,
            "Files frame inside card "+previewFilesFrame.Bounds+" in "+previewFilesCard.ClientSize);
        Verify(previewRowsFrame.Left>0&&previewRowsFrame.Top>0&&previewRowsFrame.Right<previewCard.ClientSize.Width&&previewRowsFrame.Bottom<previewCard.ClientSize.Height,
            "Rows frame inside card "+previewRowsFrame.Bounds+" in "+previewCard.ClientSize);
        CheckPreviewInset(previewFilesFrame,previewList);
        CheckPreviewInset(previewRowsFrame,previewRowsScroll);
        Control[] pager={previewFirst,previewPrev,previewPageLabel,previewNext,previewLast};
        foreach(Control c in pager){
            Verify(c.Parent==previewCard,"Pager parent "+c.Text);
            Verify(c.Top>=previewRowsFrame.Bottom,"Pager above frame "+c.Bounds+" frame "+previewRowsFrame.Bounds);
            Verify(c.Left>=0&&c.Right<=previewCard.ClientSize.Width&&c.Bottom<=previewCard.ClientSize.Height,"Pager outside card "+c.Bounds);
        }
        Verify(!previewPrev.Bounds.IntersectsWith(previewNext.Bounds)&&!previewPrev.Bounds.IntersectsWith(previewPageLabel.Bounds)&&!previewNext.Bounds.IntersectsWith(previewPageLabel.Bounds),"Pager overlap");
        Control[] jump={previewJumpLabel,previewJumpShell,previewJumpUnit,previewJumpButton};
        foreach(Control c in jump){
            Verify(c.Parent==previewCard,"Jump parent "+c.Text);
            Verify(c.Bottom<=previewRowsFrame.Top,"Jump below frame "+c.Bounds+" frame "+previewRowsFrame.Top);
            Verify(c.Left>=0&&c.Right<=previewCard.ClientSize.Width,"Jump outside card "+c.Bounds);
        }
        Verify(!previewJumpLabel.Bounds.IntersectsWith(previewJumpShell.Bounds)&&!previewJumpShell.Bounds.IntersectsWith(previewJumpUnit.Bounds)&&!previewJumpUnit.Bounds.IntersectsWith(previewJumpButton.Bounds),"Jump overlap");
        Verify(!previewNext.Bounds.IntersectsWith(previewJumpLabel.Bounds)&&!previewNext.Bounds.IntersectsWith(previewJumpShell.Bounds)&&!previewNext.Bounds.IntersectsWith(previewJumpButton.Bounds),"Pager jump overlap");
        Verify(!previewPrev.Bounds.IntersectsWith(previewJumpLabel.Bounds)&&!previewPrev.Bounds.IntersectsWith(previewJumpShell.Bounds)&&!previewPrev.Bounds.IntersectsWith(previewJumpButton.Bounds),"Pager jump overlap");
    }
    static bool IsDarkButtonInk(Color color){
        int luma=(color.R*299+color.G*587+color.B*114)/1000;
        if(luma>120)return false;
        if(color.B>=150&&color.B-color.R>90)return false;
        return true;
    }
    static bool IsCheckboxBlue(Color color){
        return color.B>=150&&color.B-color.R>=80&&color.B-color.G>=60;
    }
    void CheckButtonInkCentered(Button button,string label,int dpi){
        Verify(button!=null,"Button missing "+label);
        Verify(button.Width>0&&button.Height>0,"Button bounds "+label+" "+button.Size);
        using(var bitmap=new Bitmap(button.Width,button.Height)){
            button.DrawToBitmap(bitmap,new Rectangle(0,0,button.Width,button.Height));
            int insetX=Math.Max(4,U(5)),insetY=Math.Max(3,U(4));
            int left=bitmap.Width,right=-1,top=bitmap.Height,bottom=-1;
            for(int y=insetY;y<bitmap.Height-insetY;y++){
                for(int x=insetX;x<bitmap.Width-insetX;x++){
                    if(!IsDarkButtonInk(bitmap.GetPixel(x,y)))continue;
                    if(x<left)left=x;if(x>right)right=x;if(y<top)top=y;if(y>bottom)bottom=y;
                }
            }
            Verify(right>=left&&bottom>=top,"Button ink missing "+label+" at "+dpi+" DPI "+button.Size);
            double delta=(left+right+1)/2.0-bitmap.Width/2.0;
            double dy=(top+bottom+1-bitmap.Height)/2.0;
            const float tolerance=1.5F;
            Console.WriteLine("CENTER dpi="+dpi+" button="+label+" dx="+delta.ToString("0.00")+" dy="+dy+" tol="+tolerance.ToString("0.0")+" ink="+left+".."+right+" width="+bitmap.Width);
            Verify(Math.Abs(delta)<=tolerance&&Math.Abs(dy)<=tolerance,"Button ink off center "+label+" at "+dpi+" DPI dx="+delta+" tol="+tolerance+" ink="+left+".."+right+" width="+bitmap.Width);
        }
    }
    void CheckCheckedBoxCentered(int dpi){
        var box=new UiCheckBox();
        try{
            Controls.Add(box);
            box.SetBounds(0,0,U(160),U(30));
            box.Text="";
            box.Checked=true;
            box.CreateControl();
            Application.DoEvents();
            Verify(box.Width>0&&box.Height>0,"Checkbox bounds "+box.Size);
            using(var bitmap=new Bitmap(box.Width,box.Height)){
                box.DrawToBitmap(bitmap,new Rectangle(0,0,box.Width,box.Height));
                int minX=bitmap.Width,minY=bitmap.Height,maxX=-1,maxY=-1;
                for(int y=0;y<bitmap.Height;y++)for(int x=0;x<bitmap.Width;x++){
                    if(!IsCheckboxBlue(bitmap.GetPixel(x,y)))continue;
                    if(x<minX)minX=x;if(x>maxX)maxX=x;if(y<minY)minY=y;if(y>maxY)maxY=y;
                }
                Verify(maxX>=minX&&maxY>=minY,"Checkbox blue box missing at "+dpi+" DPI "+box.Size);
                int boxWidth=maxX-minX+1,boxHeight=maxY-minY+1;
                int[] rowMin=new int[boxHeight],rowMax=new int[boxHeight],colMin=new int[boxWidth],colMax=new int[boxWidth];
                for(int i=0;i<boxHeight;i++){rowMin[i]=bitmap.Width;rowMax[i]=-1;}
                for(int i=0;i<boxWidth;i++){colMin[i]=bitmap.Height;colMax[i]=-1;}
                for(int y=minY;y<=maxY;y++)for(int x=minX;x<=maxX;x++){
                    if(!IsCheckboxBlue(bitmap.GetPixel(x,y)))continue;
                    int ry=y-minY,rx=x-minX;
                    if(x<rowMin[ry])rowMin[ry]=x;if(x>rowMax[ry])rowMax[ry]=x;
                    if(y<colMin[rx])colMin[rx]=y;if(y>colMax[rx])colMax[rx]=y;
                }
                int markLeft=bitmap.Width,markRight=-1,markTop=bitmap.Height,markBottom=-1;
                for(int y=minY;y<=maxY;y++){
                    int ry=y-minY;if(rowMax[ry]<rowMin[ry])continue;
                    for(int x=minX;x<=maxX;x++){
                        if(x<=rowMin[ry]||x>=rowMax[ry])continue;
                        int rx=x-minX;if(colMax[rx]<colMin[rx])continue;
                        if(y<=colMin[rx]||y>=colMax[rx])continue;
                        Color c=bitmap.GetPixel(x,y);
                        if(c.R<180||c.G<180||c.B<180)continue;
                        if(x<markLeft)markLeft=x;if(x>markRight)markRight=x;if(y<markTop)markTop=y;if(y>markBottom)markBottom=y;
                    }
                }
                Verify(markRight>=markLeft&&markBottom>=markTop,"Checkbox white mark missing at "+dpi+" DPI box="+minX+","+minY+" "+boxWidth+"x"+boxHeight);
                double boxCenterX=(minX+maxX+1)/2.0,boxCenterY=(minY+maxY+1)/2.0;
                double markCenterX=(markLeft+markRight+1)/2.0,markCenterY=(markTop+markBottom+1)/2.0;
                double dx=markCenterX-boxCenterX,dy=markCenterY-boxCenterY;
                const float tolerance=1.5F;
                Console.WriteLine("CENTER dpi="+dpi+" checkbox dx="+dx.ToString("0.00")+" dy="+dy.ToString("0.00")+" tol="+tolerance.ToString("0.0")+" box="+minX+","+minY+" "+boxWidth+"x"+boxHeight+" mark="+markLeft+".."+markRight+","+markTop+".."+markBottom);
                Verify(Math.Abs(dx)<=tolerance&&Math.Abs(dy)<=tolerance,"Checkbox check mark off center at "+dpi+" DPI dx="+dx+" dy="+dy+" tol="+tolerance);
            }
        }finally{
            Controls.Remove(box);
            box.Dispose();
        }
    }
    void CheckVisualCentering(int dpi){
        ClientSize=new Size(U(1280),U(840));
        SetActiveMediaPage(1);
        LayoutInterface();
        Application.DoEvents();
        CheckButtonInkCentered(previewBrowse,"previewBrowse",dpi);
        CheckButtonInkCentered(previewRefresh,"previewRefresh",dpi);
        CheckButtonInkCentered(previewUseOutput,"previewUseOutput",dpi);
        ActionButton[] more={previewOpen,previewFirst,previewPrev,previewNext,previewLast,previewJumpButton};
        foreach(ActionButton button in more){
            if(button==null||!button.Enabled||!button.Visible)continue;
            CheckButtonInkCentered(button,button.Text,dpi);
        }
        CheckCheckedBoxCentered(dpi);
        SetActiveMediaPage(0);
        CheckButtonInkCentered(outputBrowse,"outputBrowse",dpi);
        CheckButtonInkCentered(fontBrowse,"fontBrowse",dpi);
        CheckButtonInkCentered((Button)logsCard.Controls["clearLog"],"clearLog",dpi);
        SetActiveMediaPage(2);
        CheckButtonInkCentered(muxBrowseVideo,"muxBrowseVideo",dpi);
        CheckButtonInkCentered(muxBrowseSup,"muxBrowseSup",dpi);
        CheckButtonInkCentered(muxBrowseOutput,"muxBrowseOutput",dpi);
    }
    // Use a test directory with 30+ matching pairs. First SUP must have >40 cues.
    void CheckMediaLayout(string dir,string outputPath){
        Application.DoEvents();
        Location=Screen.PrimaryScreen.WorkingArea.Location;
        Application.DoEvents();
        ClientSize=new Size(U(1280),U(840));
        SetActiveMediaPage(1);
        CheckPreviewFrames();
        CaptureMedia(Path.Combine(outputPath,"empty.png"));
        SetPreviewDirectory(dir);
        WaitFor(()=>previewCues!=null&&previewCues.Length>40&&previewRows[19].Image!=null,"preview "+previewInfo.Text);
        Verify(previewList.Items.Count>=30,"Insufficient files");
        SetActiveMediaPage(2);
        muxVideoDirBox.Text=muxSupDirBox.Text=dir;
        var scan=ScanMuxAsync();
        WaitFor(()=>scan.IsCompleted&&muxToolDetected,"scan");
        scan.GetAwaiter().GetResult();
        Verify(muxRows.Count>=30,"Scan failed "+muxStatus.Text+" "+muxNotice.Text);
        foreach(int dpi in new[]{96,120,144,192,144}){
            ApplyUiScale(dpi,null,false);
            CheckVisualCentering(dpi);
            foreach(int width in new[]{1040,1280}){
                ClientSize=new Size(U(width),U(840));
                SetActiveMediaPage(0);
                foreach(int mode in new[]{0,1}){
                    engine.SelectedIndex=mode;
                    for(int preset=0;preset<resolution.Items.Count;preset++){
                        resolution.SelectedIndex=preset;LayoutInterface();
                        CheckMediaBounds(filesCard);CheckMediaBounds(settingsCard);CheckMediaBounds(logsCard);
                        Verify(settingsViewport.Bottom<statusPanel.Top&&statusPanel.Bottom<settingsActions.Top,"Workbench actions");
                    }
                }
                resolution.SelectedIndex=1;
                if(dpi==96&&width==1280)CaptureMedia(Path.Combine(outputPath,"work.png"));
                SetActiveMediaPage(1);LayoutInterface();Verify(!previewLoading,"Unexpected SUP reload");
                CheckMediaBounds(previewPage);CheckPreviewFrames();
                Verify(previewFilesCard.Right<previewCard.Left&&previewCard.Bottom==previewPage.Height,"Card borders");
                Verify(!previewNext.Bounds.IntersectsWith(previewJumpLabel.Bounds),"Pager overlap");
                Point files=previewSearchBox.PointToScreen(Point.Empty),pager=previewPrev.PointToScreen(Point.Empty);
                previewRowsScroll.SetOffset(0);
                previewList.TopIndex=6;
                int fileIndex=previewList.TopIndex;
                Verify(fileIndex>0&&previewRowsScroll.Offset==0,"File list scroll");
                var filter=new WheelFilter(previewRowsScroll);
                var point=previewList.PointToScreen(new Point(4,4));
                var wheel=Message.Create(previewList.Handle,0x020A,new IntPtr(-120<<16),new IntPtr((point.Y<<16)|(point.X&65535)));
                Verify(!filter.PreFilterMessage(ref wheel)&&previewRowsScroll.Offset==0,"File wheel routed to rows");
                point=previewRowsScroll.PointToScreen(new Point(4,4));
                wheel.LParam=new IntPtr((point.Y<<16)|(point.X&65535));
                Verify(filter.PreFilterMessage(ref wheel)&&previewRowsScroll.Offset>0,"Wheel over subtitle rows");
                previewRowsScroll.SetOffset(previewRowsScroll.MaxOffset);
                Verify(previewRowsScroll.Offset>0&&previewList.TopIndex==fileIndex,"Row scroll");
                Verify(files==previewSearchBox.PointToScreen(Point.Empty)&&pager==previewPrev.PointToScreen(Point.Empty),"Headers moved");
                previewNext.PerformClick();
                Verify(previewPageIndex==1&&previewRowsScroll.Offset==0&&previewList.TopIndex==fileIndex,"Next");
                previewJumpBox.Text="38";JumpPreview();
                Verify(previewRowsScroll.Offset>0&&previewRows[17].Bottom-previewRowsScroll.Offset<=previewRowsScroll.Height,"Jump");
                previewPrev.PerformClick();
                Verify(previewPageIndex==0&&previewRowsScroll.Offset==0,"Previous");
                previewList.TopIndex=previewList.Items.Count-1;
                previewRowsScroll.SetOffset(previewRowsScroll.MaxOffset);
                int lastItem=previewList.Items.Count-1;
                Rectangle lastBounds=previewList.GetItemRectangle(lastItem);
                Verify(previewList.TopIndex>0&&lastBounds.Height>0&&lastBounds.Top>=0&&lastBounds.Bottom<=previewList.ClientSize.Height,"File list bottom");
                Verify(previewRowsScroll.MaxOffset>0&&previewRowsScroll.Offset==previewRowsScroll.MaxOffset,"Rows bottom");
                Verify(previewRows[19].Bottom-previewRowsScroll.Offset<=previewRowsScroll.Height,"Rows bottom bounds");
                CheckPreviewFrames();
                if(dpi==96&&width==1280){
                    WaitFor(()=>previewRows[19].Image!=null,"loaded bottom screenshot");
                    CaptureMedia(Path.Combine(outputPath,"bottom-96.png"));
                    previewLast.PerformClick();
                    Verify(!previewLast.Enabled&&!previewNext.Enabled&&previewPageIndex==previewPageCount-1,"Last page");
                    int last=(previewCues.Length-1)%previewRows.Length;
                    WaitFor(()=>previewRows[last].Image!=null,"last subtitle");
                    previewRowsScroll.SetOffset(previewRowsScroll.MaxOffset);
                    Verify(previewRows[last].Number==previewCues.Length&&previewRows[last].Bottom-previewRowsScroll.Offset<=previewRowsScroll.Height,"Final cue reachable");
                    CaptureMedia(Path.Combine(outputPath,"last-96.png"));
                    previewFirst.PerformClick();
                    Verify(!previewPrev.Enabled&&!previewFirst.Enabled&&previewPageIndex==0&&previewRowsScroll.Offset==0,"First page");
                }
                previewRowsScroll.SetOffset(0);
                previewList.TopIndex=fileIndex;
                SetActiveMediaPage(2);
                WaitFor(()=>previewRows[19].Image!=null,"background preview");
                CheckMediaBounds(muxPage);
                var row=muxRows[0];
                Verify(row.Name.Font.Size==previewList.Font.Size&&row.Choice.Font.Size==muxLanguage.Font.Size,"DPI mismatch");
                Verify(row.Name.Right<row.Choice.Left,"Mux overlap");
                var scroll=(ScrollHost)muxRowsHost.Parent;
                Point submit=muxSubmitButton.PointToScreen(Point.Empty);
                scroll.SetOffset(scroll.MaxOffset);
                Verify(scroll.Offset>0&&submit==muxSubmitButton.PointToScreen(Point.Empty),"Mux toolbar moved");
                scroll.SetOffset(0);
                previewList.TopIndex=0;
                if(width==1280&&(dpi==96||dpi==144)){
                    CaptureMedia(Path.Combine(outputPath,"mux-"+dpi+".png"));
                    SetActiveMediaPage(1);
                    CaptureMedia(Path.Combine(outputPath,"preview-"+dpi+".png"));
                    SetDarkMode(true);
                    CaptureMedia(Path.Combine(outputPath,"dark-"+dpi+".png"));
                    SetDarkMode(false);
                }
                Console.WriteLine("PASS "+dpi+" DPI at "+width);
            }
            SetActiveMediaPage(2);
            var old=muxRows[0].Name;
            var repeat=ScanMuxAsync();WaitFor(()=>repeat.IsCompleted,"rescan");
            Verify(old.IsDisposed&&!designFonts.ContainsKey(old)&&muxRows[0].Choice.Font.Size==muxLanguage.Font.Size,"Rescan font lifecycle");
        }
        MinimumSize=Size.Empty;
        ClientSize=new Size(U(960),U(680));
        SetActiveMediaPage(0);
        CheckMediaBounds(filesCard);CheckMediaBounds(settingsCard);CheckMediaBounds(logsCard);
        Verify(ClientRectangle.Contains(logsCard.Bounds),"Small screen log clipped");
        SetActiveMediaPage(1);CheckMediaBounds(previewPage);CheckPreviewFrames();
        SetActiveMediaPage(2);CheckMediaBounds(muxPage);
        Console.WriteLine("PASS compact 960x680");
    }
    [STAThread] public static int Main(string[] args){
        try{
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using(var form=new MainForm()){
                form.ShowInTaskbar=false;form.Opacity=0;
                Exception failure=null;
                form.Shown+=(s,e)=>form.BeginInvoke((Action)(()=>{
                    try{form.CheckMediaLayout(Path.GetFullPath(args[0]),args[1]);}
                    catch(Exception ex){failure=ex;}
                    finally{form.Close();}
                }));
                Application.Run(form);
                if(failure!=null){Console.Error.WriteLine(failure);return 1;}
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
}
