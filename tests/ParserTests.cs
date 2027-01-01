using System;
using System.IO;
using System.Linq;
using System.Text;
using StandaloneAssRocket;

static class ParserTests {
    const string Header="[Script Info]\r\nPlayResX: 1280\r\nPlayResY: 720\r\n[Events]\r\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\r\n";
    static string root;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static string Write(string name,string events,Encoding encoding){string path=Path.Combine(root,name+".ass");File.WriteAllText(path,Header+events,encoding);return path;}
    static void Reject(string name,string events){string path=Write(name,events,new UTF8Encoding(true));try{AssParser.Read(path);throw new Exception("Accepted invalid event: "+name);}catch(ConversionException){Console.WriteLine("PASS rejects "+name);}}
    static int Main(string[] args){try{return Run(args);}catch(Exception e){Console.Error.WriteLine("FAIL "+e.Message);return 1;}}
    static int Run(string[] args){
        root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);
        const string visible="Dialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,Visible{\\fnKeepFont}\r\n";
        const string emptyZero="Dialogue: 0,0:00:00.00,0:00:00.00,Default,,0,0,0,,\r\n";
        const string emptyInvalid="Dialogue: 0,bad,bad,Default,,0,0,0,,   \r\n";
        const string emptyTail="Dialogue: 0,0:40:00.00,0:50:00.00,Default,,0,0,0,,\r\n";
        const string drawing="Dialogue: 0,0:00:02.00,0:00:03.00,Default,,0,0,0,,{\\p1}m 0 0 l 40 0 40 40 0 40\r\n";
        foreach(Encoding encoding in new Encoding[]{new UTF8Encoding(true),new UTF8Encoding(false),Encoding.GetEncoding(936)}){
            string source=Write("mixed-"+encoding.CodePage+"-"+encoding.GetPreamble().Length,emptyZero+visible+emptyInvalid+emptyTail+drawing+"Comment: 0,bad,bad,Default,,0,0,0,,注释\r\n",encoding);
            byte[] original=File.ReadAllBytes(source);var info=AssParser.Read(source);
            Check(info.Events==2&&info.SkippedEmptyLines.Count==3&&info.LastEnd==3,"empty rows excluded from count and tail ("+encoding.CodePage+", BOM "+encoding.GetPreamble().Length+")");
            Check(info.Fonts.Contains("KeepFont"),"visible inline font retained");
            string copy=Path.ChangeExtension(source,".clean.ass");AssParser.WriteConversionCopy(source,copy,info);var cleaned=AssParser.Read(copy);
            Check(cleaned.Events==2&&cleaned.SkippedEmptyLines.Count==0&&cleaned.LastEnd==3,"temporary copy removes only empty rows");
            Check(File.ReadAllBytes(copy).Take(encoding.GetPreamble().Length).SequenceEqual(encoding.GetPreamble()),"encoding preamble preserved");
            Check(File.ReadAllBytes(source).SequenceEqual(original),"original ASS unchanged");
        }
        foreach(Encoding encoding in new Encoding[]{new UTF8Encoding(true),new UTF8Encoding(false),Encoding.GetEncoding(936)}){
            string label=encoding.CodePage+", BOM "+encoding.GetPreamble().Length;
            string withEmpty=Write("avs-empty-"+encoding.CodePage+"-"+encoding.GetPreamble().Length,emptyZero+visible+emptyTail+drawing+"Comment: 0,bad,bad,Default,,0,0,0,,注释\r\n",encoding);
            byte[] original=File.ReadAllBytes(withEmpty);var info=AssParser.Read(withEmpty);
            string avsCopy=Path.Combine(root,"avs-empty-"+encoding.CodePage+"-"+encoding.GetPreamble().Length+".clean.ass");
            AssParser.WriteConversionCopy(withEmpty,avsCopy,info,true);byte[] copied=File.ReadAllBytes(avsCopy);
            Check(copied.Length>=3&&copied[0]==0xef&&copied[1]==0xbb&&copied[2]==0xbf&&!(copied.Length>=6&&copied[3]==0xef&&copied[4]==0xbb&&copied[5]==0xbf),"AviSynth copy writes single UTF-8 BOM ("+label+", empty rows)");
            string avsText=new UTF8Encoding(false,true).GetString(copied,3,copied.Length-3);var cleaned=AssParser.Read(avsCopy);
            Check(cleaned.Events==2&&cleaned.SkippedEmptyLines.Count==0&&cleaned.LastEnd==3,"AviSynth copy removes only empty rows ("+label+")");
            Check(avsText.Contains("Visible{\\fnKeepFont}\r\n")&&avsText.Contains("{\\p1}m 0 0 l 40 0 40 40 0 40\r\n")&&avsText.Contains("Comment: 0,bad,bad,Default,,0,0,0,,注释\r\n"),"AviSynth copy preserves tags and CRLF ("+label+")");
            Check(File.ReadAllBytes(withEmpty).SequenceEqual(original),"original ASS unchanged after AviSynth copy ("+label+")");

            string plain=Write("avs-plain-"+encoding.CodePage+"-"+encoding.GetPreamble().Length,visible+"Comment: 0,bad,bad,Default,,0,0,0,,注释\r\n",encoding);
            original=File.ReadAllBytes(plain);info=AssParser.Read(plain);
            Check(info.SkippedEmptyLines.Count==0,"plain source has no empty rows ("+label+")");
            string plainCopy=Path.Combine(root,"avs-plain-"+encoding.CodePage+"-"+encoding.GetPreamble().Length+".clean.ass");
            AssParser.WriteConversionCopy(plain,plainCopy,info,true);copied=File.ReadAllBytes(plainCopy);
            Check(copied.Length>=3&&copied[0]==0xef&&copied[1]==0xbb&&copied[2]==0xbf&&!(copied.Length>=6&&copied[3]==0xef&&copied[4]==0xbb&&copied[5]==0xbf),"AviSynth copy writes single UTF-8 BOM ("+label+", no empty rows)");
            avsText=new UTF8Encoding(false,true).GetString(copied,3,copied.Length-3);
            Check(avsText.Contains("Visible{\\fnKeepFont}\r\n")&&avsText.Contains("Comment: 0,bad,bad,Default,,0,0,0,,注释\r\n"),"AviSynth copy preserves text and CRLF without empty rows ("+label+")");
            Check(File.ReadAllBytes(plain).SequenceEqual(original),"original ASS unchanged after plain AviSynth copy ("+label+")");
            string legacyCopy=Path.Combine(root,"legacy-plain-"+encoding.CodePage+"-"+encoding.GetPreamble().Length+".clean.ass");
            AssParser.WriteConversionCopy(plain,legacyCopy,info);
            Check(File.ReadAllBytes(legacyCopy).SequenceEqual(original),"default copy keeps original bytes without empty rows ("+label+")");
        }
        string lfPath=Path.Combine(root,"avs-lf.ass");
        File.WriteAllText(lfPath,(Header+emptyZero+visible+drawing).Replace("\r\n","\n"),new UTF8Encoding(false));
        byte[] lfOriginal=File.ReadAllBytes(lfPath);var lfInfo=AssParser.Read(lfPath);
        string lfCopy=Path.Combine(root,"avs-lf.clean.ass");AssParser.WriteConversionCopy(lfPath,lfCopy,lfInfo,true);
        byte[] lfBytes=File.ReadAllBytes(lfCopy);string lfText=new UTF8Encoding(false,true).GetString(lfBytes,3,lfBytes.Length-3);
        Check(lfBytes.Length>=4&&lfBytes[0]==0xef&&lfBytes[1]==0xbb&&lfBytes[2]==0xbf&&lfBytes[3]==(byte)'[',"LF AviSynth copy writes single UTF-8 BOM");
        Check(!lfText.Contains("\r\n")&&lfText.Contains("Visible{\\fnKeepFont}\n")&&lfText.Contains("{\\p1}m 0 0 l 40 0 40 40 0 40\n"),"LF AviSynth copy preserves LF and tags");
        Check(File.ReadAllBytes(lfPath).SequenceEqual(lfOriginal),"LF original ASS unchanged after AviSynth copy");
        string fade=visible.Replace("Visible",@"{\fad(250,100)}中文,对白");
        string fadeCopy=Write("fade",fade+fade+visible.Replace("Visible",@"{\fad(0,300)}尾"),new UTF8Encoding(false));
        Check(AssParser.GuardFadeStarts(fadeCopy)==1,"shared fade start sampled once, fade-out ignored");
        string guarded=File.ReadAllText(fadeCopy);
        Check(guarded.Contains("0:00:01.01,0:00:01.05")&&guarded.Contains(@"\alpha&HFF&")&&guarded.Contains(fade.Trim()),"invisible sample preserves dialogue and fade tags");
        Check(AssParser.GuardFadeStarts(lfCopy)==0&&File.ReadAllBytes(lfCopy).SequenceEqual(lfBytes),"non-fading ASS unchanged");
        Reject("nonempty-zero-duration","Dialogue: 0,0:00:00.00,0:00:00.00,Default,,0,0,0,,Visible\r\n");
        Reject("nonempty-reversed-time","Dialogue: 0,0:00:02.00,0:00:01.00,Default,,0,0,0,,Visible\r\n");
        Reject("nonempty-invalid-time","Dialogue: 0,bad,0:00:02.00,Default,,0,0,0,,Visible\r\n");
        Reject("malformed-fields","Dialogue: 0,0:00:00.00\r\n"+visible);
        Reject("all-empty",emptyZero+emptyTail);
        string tagged=Write("tagged",visible+"Dialogue: 0,0:00:02.00,0:00:03.00,Default,,0,0,0,,{\\alpha&HFF&}Content\r\n",new UTF8Encoding(false));
        Check(AssParser.Read(tagged).Events==2,"tagged/transparent content not inferred as empty");
        if(args.Length>1){
            string path=args[1];byte[] original=File.ReadAllBytes(path);var info=AssParser.Read(path);
            string copy=Path.Combine(root,"user-regression.clean.ass");AssParser.WriteConversionCopy(path,copy,info);var cleaned=AssParser.Read(copy);
            Check(info.SkippedEmptyLines.Count==12,"Komi-san sample skips 12 empty events");
            Check(info.Events==cleaned.Events&&info.LastEnd==cleaned.LastEnd&&cleaned.SkippedEmptyLines.Count==0,"Komi-san sample preflight and temporary copy agree");
            Check(File.ReadAllBytes(path).SequenceEqual(original),"Komi-san original unchanged");
            Console.WriteLine("Sample: "+info.Events+" retained events; tail "+info.LastEnd+" seconds; skipped lines "+String.Join(",",info.SkippedEmptyLines));
        }
        return 0;
    }
}
