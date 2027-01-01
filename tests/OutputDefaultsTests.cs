using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using StandaloneAssRocket;

static class OutputDefaultsTests {
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance;
    static T Field<T>(MainForm form,string name){return (T)typeof(MainForm).GetField(name,Flags).GetValue(form);}
    static string SafeName(string name){return (string)typeof(MainForm).GetMethod("SafeName",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{name});}
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);Console.WriteLine("PASS "+text);}
    static void Convert(MainForm form){
        var task=(Task)typeof(MainForm).GetMethod("ConvertAsync",Flags).Invoke(form,null);var deadline=DateTime.UtcNow.AddSeconds(120);
        while(!task.IsCompleted){Application.DoEvents();Thread.Sleep(10);if(DateTime.UtcNow>deadline)throw new Exception("Default-output conversion timeout");}
        task.GetAwaiter().GetResult();Application.DoEvents();
        foreach(ListViewItem item in Field<ListView>(form,"queue").Items)Check(item.SubItems[0].Text=="完成","batch output completed: "+item.SubItems[2].Text);
    }
    static void VerifyBdn(string path){var xml=new XmlDocument();xml.Load(path);Check(xml.SelectNodes("//Graphic").Count>0&&xml.SelectNodes("//Graphic").Cast<XmlNode>().All(x=>File.Exists(Path.Combine(Path.GetDirectoryName(path),x.InnerText.Trim()))),"BDN PNG references resolve beside source: "+path);}
    [STAThread]static int Main(string[] args){try{Run(Path.GetFullPath(args[0]));return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
    static void Run(string root){
        Application.EnableVisualStyles();string work=Path.Combine(root,"qa","output-defaults-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
        byte[] original=File.ReadAllBytes(Path.Combine(root,"qa","fixture.ass"));
        Check(SafeName("字幕【测试】 [01]  (A)！？，。")=="字幕【测试】 [01]  (A)！？，。","legal Chinese characters, punctuation, brackets and repeated spaces are preserved");
        Check(SafeName("a/b\\c:d*e?f\"g<h>i|j\u0001k")=="a_b_c_d_e_f_g_h_i_j_k","path separators, control and invalid filename characters are replaced safely");
        Check(SafeName("..")=="subtitle","dot-only names fall back to subtitle");
        string longName=SafeName(String.Concat(Enumerable.Repeat("😀",100)));
        Check(longName.Length>0&&Encoding.UTF8.GetByteCount(longName)<=244&&!Char.IsHighSurrogate(longName[longName.Length-1]),"safe names are bounded without splitting surrogate pairs");
        string literalRoot=Path.Combine(work,"literal-collision");Directory.CreateDirectory(literalRoot);
        File.WriteAllText(Path.Combine(literalRoot,"a[b]_000000.png"),"existing");File.WriteAllText(Path.Combine(literalRoot,"ac_000000.png"),"other");
        using(var probe=new MainForm()){
            var reserve=typeof(MainForm).GetMethod("ReserveOutputName",Flags);
            Check((string)reserve.Invoke(probe,new object[]{"a[b].ass",literalRoot,new HashSet<string>(StringComparer.OrdinalIgnoreCase)})=="a[b]_2","literal BDN PNG prefix collisions are reserved without wildcards");
            Check((string)reserve.Invoke(probe,new object[]{"a[c].ass",literalRoot,new HashSet<string>(StringComparer.OrdinalIgnoreCase)})=="a[c]","wildcard-like names do not reserve unrelated PNGs");
            probe.Close();
        }
        foreach(int engine in new[]{1,0}){
            string sourceA=Path.Combine(work,"engine-"+engine,"a"),sourceB=Path.Combine(work,"engine-"+engine,"b");Directory.CreateDirectory(sourceA);Directory.CreateDirectory(sourceB);
            string a=Path.Combine(sourceA,"shared.ass"),b=Path.Combine(sourceB,"shared.ass");File.WriteAllBytes(a,original);File.WriteAllBytes(b,original);
            string specialName="字幕【测试】 [01]  标题！",special=Path.Combine(sourceA,specialName+".ass");File.WriteAllBytes(special,original);
            string unrelated=Path.Combine(sourceA,".work-keep");Directory.CreateDirectory(unrelated);File.WriteAllText(Path.Combine(unrelated,"notes.txt"),"keep source folder contents");
            using(var form=new MainForm()){
                typeof(MainForm).GetField("tools",Flags).SetValue(form,Path.Combine(root,"app","tools"));form.Show();Application.DoEvents();
                Check(Field<UiSelect>(form,"engine").SelectedIndex==1,"default engine is libass");Field<UiSelect>(form,"engine").SelectedIndex=engine;
                Field<UiSelect>(form,"resolution").SelectedIndex=0;Field<UiSelect>(form,"format").SelectedIndex=2;Field<TextBox>(form,"fontDirectory").Text=Path.Combine(root,"qa","字体目录 测试");
                Check(String.IsNullOrWhiteSpace(Field<TextBox>(form,"output").Text),"default output field uses source-directory mode");
                typeof(MainForm).GetMethod("AddFiles",Flags).Invoke(form,new object[]{new[]{a,b,special}});
                Check(String.IsNullOrWhiteSpace(Field<TextBox>(form,"output").Text)&&form.ResolveOutputDirectory(a)==sourceA&&form.ResolveOutputDirectory(b)==sourceB,"adding files from different folders retains per-file output directories");
                Convert(form);
                foreach(string source in new[]{sourceA,sourceB}){
                    Check(File.Exists(Path.Combine(source,"shared.sup"))&&File.Exists(Path.Combine(source,"shared.xml")),"SUP and BDN use original basename in each source directory: engine "+engine);
                    VerifyBdn(Path.Combine(source,"shared.xml"));Check(!Directory.Exists(Path.Combine(source,"subtitle-output"))&&!File.Exists(Path.Combine(source,"shared_2.sup")),"no subtitle-output folder or unnecessary suffix is created");
                    Check(File.ReadAllBytes(Path.Combine(source,"shared.ass")).SequenceEqual(original),"conversion preserves original ASS");
                }
                string specialBase=Path.Combine(sourceA,specialName);
                Check(File.Exists(specialBase+".sup")&&File.Exists(specialBase+".xml")&&!File.Exists(Path.Combine(sourceA,"subtitle.sup")),"special names preserve Chinese punctuation, brackets and repeated spaces: engine "+engine);
                VerifyBdn(specialBase+".xml");var specialXml=new XmlDocument();specialXml.Load(specialBase+".xml");
                Check(specialXml.SelectNodes("//Graphic").Cast<XmlNode>().All(x=>x.InnerText.StartsWith(specialName+"_",StringComparison.Ordinal)),"BDN PNG references match the final output name: engine "+engine);
                Check(File.ReadAllBytes(specialBase+".ass").SequenceEqual(original),"special-name conversion preserves original ASS");
                Check(File.Exists(Path.Combine(unrelated,"notes.txt")),"source-directory mode does not clean unrelated .work folders");
                form.Close();
            }
            if(engine!=0)continue;
            using(var form=new MainForm()){
                typeof(MainForm).GetField("tools",Flags).SetValue(form,Path.Combine(root,"app","tools"));form.Show();Application.DoEvents();
                Field<UiSelect>(form,"engine").SelectedIndex=engine;Field<UiSelect>(form,"resolution").SelectedIndex=0;Field<UiSelect>(form,"format").SelectedIndex=1;Field<TextBox>(form,"fontDirectory").Text=Path.Combine(root,"qa","字体目录 测试");
                string common=Path.Combine(work,"common-output");Field<TextBox>(form,"output").Text=common;
                typeof(MainForm).GetMethod("AddFiles",Flags).Invoke(form,new object[]{new[]{a,b}});Check(Field<TextBox>(form,"output").Text==common&&form.ResolveOutputDirectory(a)==common,"explicit common output directory remains selected after adding files");
                Convert(form);Check(File.Exists(Path.Combine(common,"shared.xml"))&&File.Exists(Path.Combine(common,"shared_2.xml")),"common output directory reserves distinct names for colliding source basenames");VerifyBdn(Path.Combine(common,"shared.xml"));VerifyBdn(Path.Combine(common,"shared_2.xml"));
                Field<TextBox>(form,"output").Clear();Check(form.ResolveOutputDirectory(a)==sourceA&&form.ResolveOutputDirectory(b)==sourceB,"clearing output directory restores source-directory mode");form.Close();
            }
        }
        Console.WriteLine("All default output checks passed.");
    }
}
