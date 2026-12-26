using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Workshop {
    internal static partial class Profile {
        static partial class TexturePools {
            // VISE v1.0.1 plugins/runner_paths.hpp and vodka_paths.hpp.
            // Hints are read-only. A higher priority data/ttdb directory wins
            // even when its vehicle file is missing, unsafe or unsupported.
            static bool Absolute(string path) {
                if(String.IsNullOrEmpty(path))return false;
                Require(!path.Replace('/','\\').StartsWith(@"\\",StringComparison.Ordinal),Unsafe);
                return path.Length>=3 && path[1]==':' && (path[2]=='\\'||path[2]=='/');
            }
            static string Probe(string dir) {
                if(!Absolute(dir))return "";
                foreach(var root in new[]{dir,Join(dir,"game"),Join(dir,"GTA6"),Join(dir,"content")}){
                    var path=Local(Join(root,@"data\ttdb"));
                    Require(path!="",Unsafe);
                    GarageFile.Safe(path);
                    if(Directory.Exists(path)){
                        var found=Local(root);
                        Require(found!="",Unsafe);
                        return found;
                    }
                }
                return "";
            }
            // Mirror the launcher's limited JSON string reader. In particular,
            // it prefers key names in this order, and only unescapes separators.
            static string VodkaHint(byte[] data) {
                // Keep byte offsets intact if a multibyte character straddles
                // the 64 KiB limit. Only the selected value is decoded as UTF-8.
                var bytes=Encoding.GetEncoding(28591);
                string text=bytes.GetString(data);
                foreach(string key in new[]{"gameDir","game_dir","gamePath","game_path","installDir","titleDir"}){
                    int from=0;
                    while(from<text.Length){
                        int pos=text.IndexOf("\""+key+"\"",from,StringComparison.Ordinal);
                        if(pos<0)break;
                        int colon=text.IndexOf(':',pos+key.Length+2);
                        if(colon<0)break;
                        int i=colon+1;
                        while(i<text.Length && " \t\r\n".IndexOf(text[i])>=0)i++;
                        if(i>=text.Length)break;
                        if(text[i]!='"'){from=i+1;continue;}
                        var value=new StringBuilder();
                        bool valid=true;
                        for(i++;i<text.Length && text[i]!='"';i++){
                            if(text[i]=='\\' && (++i==text.Length || (text[i]!='\\' && text[i]!='/'))){
                                valid=false;break;
                            }
                            if(text[i]<' '){valid=false;break;}
                            value.Append(text[i]);
                        }
                        if(valid && i<text.Length && value.Length>0)
                            return new UTF8Encoding(false,true).GetString(bytes.GetBytes(value.ToString()));
                        from=i+1;
                    }
                }
                return "";
            }
            static string Hint(string dir,bool vodka) {
                if(!Absolute(dir))return "";
                var file=Local(Join(dir,vodka?Config:"game-dir.txt"));
                Require(file!="",Unsafe);
                GarageFile.Safe(file);
                if(!File.Exists(file))return "";
                using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                using(var reader=new BinaryReader(stream)){
                    Require(Vice.SingleFile(stream),Unsafe);
                    var data=reader.ReadBytes(65536);
                    try {
                        if(vodka)return VodkaHint(data);
                        int end=Array.IndexOf(data,(byte)'\n');
                        if(end<0){
                            Require(stream.Length==data.Length,Unsafe);
                            end=data.Length;
                        }
                        int start=end>=3&&data[0]==0xef&&data[1]==0xbb&&data[2]==0xbf?3:0;
                        string line=new UTF8Encoding(false,true).GetString(data,start,end-start)
                            .TrimEnd('\r',' ','\t').TrimStart(' ','\t');
                        return line.Length>=2&&line[0]=='"'&&line[line.Length-1]=='"'?line.Substring(1,line.Length-2):line;
                    }catch(DecoderFallbackException){return "";}
                }
            }
            static string ModernRoot(string root,string exe,string working) {
                string found;
                foreach(var name in new[]{"VISE_GAME_DIR","LARP_GAME_DIR","VICTORY_GAME_EXE"}){
                    var dir=Environment.GetEnvironmentVariable(name);
                    if(!Absolute(dir))continue;
                    if(name=="VICTORY_GAME_EXE")dir=Path.GetDirectoryName(dir);
                    if((found=Probe(dir))!="")return found;
                }
                var parent=Path.GetDirectoryName(root);
                var exeParent=Path.GetDirectoryName(exe);
                foreach(var dir in new[]{exe,exeParent,root,parent}.Distinct(Same))
                    if((found=Probe(dir))!="")return found;
                var local=Environment.GetEnvironmentVariable("LOCALAPPDATA");
                var app=Environment.GetEnvironmentVariable("APPDATA");
                foreach(var dir in new[]{root,parent,exe,exeParent,Join(local,"Darner"),Join(app,"Darner"),Join(local,"Hustler")}.Distinct(Same))
                    if((found=Probe(Hint(dir,false)))!="")return found;
                foreach(var dir in new[]{Join(app,"app.skuza.vodka"),Join(local,"VODKA"),Join(local,"app.skuza.vodka")})
                    if((found=Probe(Hint(dir,true)))!="")return found;
                return Probe(working);
            }
            static string ModernRoot(Report d) {
                // The selected runner contains both the host executable and
                // the plugins. HostPath is the optional front end. Only use
                // its known launch directory, never OASIS's own process CWD.
                return ModernRoot(d.pair.runner,d.pair.runner,
                    d.HostPath==""?"":Path.GetDirectoryName(d.HostPath));
            }
        }
    }
}
