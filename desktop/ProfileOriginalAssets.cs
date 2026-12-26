using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Workshop {
    internal static partial class Profile {
        static partial class Originals {
            static readonly string[] Engine={@"plugins\vise-vfs.asi",@"plugins\vise-textures.asi","vise_core.dll","xinput1_4.dll"};
            const string Stream=@"mods\stream";
            static partial void CheckSoundScript(string folder,ref bool known);
            internal static bool KnownScripts(string root) {
                string dir=Join(root,@"mods\scripts");
                if(!Directory.Exists(dir))return !File.Exists(dir);
                if(Local(dir)=="")return false;
                foreach(var folder in Directory.EnumerateFileSystemEntries(dir)) {
                    if(!Directory.Exists(folder)||Local(folder)=="")return false;
                    bool sound=false;
                    CheckSoundScript(folder,ref sound);
                    if(!sound)return false;
                }
                return true;
            }
            static void ValidateRoot(string home,Report d) {
                Vice.Target(home,d);
                Require(Local(Join(d.pair.runner,Stream))!="" && Directory.Exists(Join(d.pair.runner,Stream)) &&
                    !Has(d.pair.runner,@"plugins\vise-vfs.ini"),"独立配置的流式目录或配置文件不匹配。");
                var options=new Dictionary<string,string>(Same);
                var ini=Join(d.pair.runner,"vise-vfs.ini");
                var section="";
                foreach(string line in Utf8.GetString(Vice.Read(ini,131072,true)).TrimStart('\ufeff').Split('\n')){
                    string text=line.Trim();
                    if(text.StartsWith("[")){section=text;continue;}
                    if(!Same.Equals(section,"[vfs]")||text.StartsWith(";")||text.StartsWith("#"))continue;
                    int equal=text.IndexOf('=');
                    if(equal>0)options.Add(text.Substring(0,equal).Trim(),text.Substring(equal+1).Trim());
                }
                string path,mode;
                Require(options.TryGetValue("stream_dir",out path)&&Same.Equals(path.Replace('/','\\'),Stream) &&
                    options.TryGetValue("enable_stream_overrides",out mode)&&Same.Equals(mode,"true"),
                    "需要启用当前工坊配置的 mods/stream 流式加载。");
            }
            internal static void RequireStandalone(string root){
                const string message="检测到旧版专车包或未完成的操作。请先用旧版停用专车包并完成恢复，工坊未覆盖旧文件。";
                Require(!Has(root,"workshop-originals-pending.json")&&!Has(root,@"WorkshopVehicles\joint.json"),message);
                if(!Has(root,"workshop-originals-v1.json"))return;
                var state=ReadMap(Join(root,"workshop-originals-v1.json"));
                Require(state!=null&&!state.Values.Any(v=>String.Equals(v,"enabled")),message);
            }
        }
    }
}
