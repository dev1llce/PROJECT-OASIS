// Built with the desktop sources only by texture-paths.test.cjs. No game
// files or binaries are needed. Every path hint is local to the child process.
using System;
using System.IO;

namespace Workshop {
    internal static partial class Profile {
        static partial class TexturePools {
            static string Tree(string path) {
                Directory.CreateDirectory(Join(path,@"data\ttdb"));
                return path;
            }
            static void Expect(string expected,string actual) {
                if(!Same.Equals(expected,actual))throw new Exception("Expected "+expected+", got "+actual);
            }
            static void Blocked(Action action,string reason) {
                try{action();}catch(InvalidOperationException e){
                    if(e.Message.Contains(reason))return;
                    throw;
                }
                throw new Exception("Expected rejection: "+reason);
            }
            static void Put(string dir,string name,string content) {
                Directory.CreateDirectory(Path.GetDirectoryName(Join(dir,name)));
                File.WriteAllText(Join(dir,name),content,Utf8);
            }
            internal static void TestPaths(string temp) {
                var app=Join(temp,"app");
                var local=Join(temp,"local");
                Environment.SetEnvironmentVariable("APPDATA",app);
                Environment.SetEnvironmentVariable("LOCALAPPDATA",local);
                var bin=Join(temp,@"host\bin");
                var exe=Join(temp,@"runtime\bin");
                var cwd=Tree(Join(temp,"working"));
                var env=Join(temp,"override");
                var content=Tree(Join(env,"content"));
                var larp=Tree(Join(temp,"larp"));
                var victory=Tree(Join(temp,"victory"));
                Environment.SetEnvironmentVariable("VISE_GAME_DIR",env);
                Environment.SetEnvironmentVariable("LARP_GAME_DIR",larp);
                Environment.SetEnvironmentVariable("VICTORY_GAME_EXE",Join(victory,"unused.exe"));
                Func<string> resolve=()=>ModernRoot(bin,exe,cwd);
                Expect(content,resolve());
                Expect(Tree(Join(env,"GTA6")),resolve());
                Expect(Tree(Join(env,"game")),resolve());
                Expect(Tree(env),resolve());
                Environment.SetEnvironmentVariable("VISE_GAME_DIR","relative");
                Expect(larp,resolve());
                Environment.SetEnvironmentVariable("LARP_GAME_DIR",null);
                Expect(victory,resolve());
                Environment.SetEnvironmentVariable("VICTORY_GAME_EXE",null);
                Expect(cwd,resolve());
                Tree(temp);
                Expect("",ModernRoot(bin,exe,"")); // ignore the test process CWD
                var vodka=Tree(Join(temp,"游戏 library"));
                var cfg=Join(local,"app.skuza.vodka");
                Put(cfg,Config,"{\"gameDir\":\"bad\\t\",\"titleDir\":\""+vodka.Replace("\\","\\/")+"\"}");
                Expect(vodka,resolve());
                Put(Join(local,"VODKA"),Config,Json.Serialize(new{game_path=larp}));
                Expect(larp,resolve());
                var roaming=Join(app,"app.skuza.vodka");
                Put(roaming,Config,Json.Serialize(new{gamePath=larp,gameDir=vodka+"\\"}));
                Expect(vodka,resolve());
                Put(roaming,Config,new string(' ',65536)+Json.Serialize(new{gameDir=vodka}));
                Expect(larp,resolve());
                Put(Join(local,"Hustler"),"game-dir.txt",victory);
                Expect(victory,resolve());
                Put(Join(app,"Darner"),"game-dir.txt",env);
                Expect(env,resolve());
                Put(Join(local,"Darner"),"game-dir.txt",vodka);
                Expect(vodka,resolve());
                Put(exe,"game-dir.txt",larp);
                Expect(larp,resolve());
                Put(Path.GetDirectoryName(bin),"game-dir.txt",victory);
                Expect(victory,resolve());
                Put(bin,"game-dir.txt","\ufeff \t\""+vodka+"\" \t\r\n"+larp);
                Expect(vodka,resolve());
                Expect("",LegacyRoot(bin));
                var sibling=Tree(Join(temp,@"host\game"));
                Expect(sibling,LegacyRoot(bin));
                Expect(sibling,resolve());
                Expect(Tree(bin),resolve());
                Expect(Tree(Path.GetDirectoryName(exe)),resolve());
                Expect(Tree(exe),resolve());
                Expect(bin,LegacyRoot(bin));
                var report=new Report{pair=new Pair(vodka,bin,true),hasVise=true,compatible=true};
                var isolated=new Report{pair=new Pair(vodka,bin),hasVise=true,compatible=true,isolated=true,
                    hasLauncher=true,hasGame=true,matched=true};
                Environment.SetEnvironmentVariable("VISE_GAME_DIR",env);
                Put(bin,"vise-bundle.json",Json.Serialize(new{version="0.9.0",target_build=Supported}));
                Blocked(()=>Preflight(report),Join(bin,Vehicles));
                Blocked(()=>Preflight(isolated),Join(vodka,Vehicles));
                Put(bin,"vise-bundle.json",Json.Serialize(new{version="1.0.1",target_build=Supported,platform="windows-x64"}));
                Blocked(()=>Preflight(report),Join(env,Vehicles));
                Blocked(()=>Preflight(isolated),Join(env,Vehicles));
                Put(env,Vehicles,"invalid");
                Blocked(()=>Preflight(report),Mismatch);
                Expect("invalid",File.ReadAllText(Join(env,Vehicles)));
                Require(!File.Exists(Join(bin,Vehicles))&&!File.Exists(Join(vodka,Vehicles)),Unsafe);
                if(Directory.Exists(Join(temp,"redirect"))){
                    Environment.SetEnvironmentVariable("VISE_GAME_DIR",Join(temp,"redirect"));
                    Blocked(()=>resolve(),Unsafe);
                }
                Environment.SetEnvironmentVariable("VISE_GAME_DIR",@"\\invalid\share");
                Blocked(()=>resolve(),Unsafe);
                Environment.SetEnvironmentVariable("VISE_GAME_DIR",env+":stream");
                Blocked(()=>resolve(),Unsafe);
            }
        }
        static int Main() {
            var temp=Local(Directory.GetCurrentDirectory());
            if(!Path.GetFileName(temp).StartsWith("otp-") || !File.Exists(Join(temp,"TexturePaths.exe")))
                throw new Exception("Run through texture-paths.test.cjs");
            try { TexturePools.TestPaths(temp);return 0; }
            catch(Exception e){
                Console.Error.WriteLine(e.GetType().Name+" "+e.Message);
                return 1;
            }
        }
    }
}
