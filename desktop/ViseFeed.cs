using System;
using System.IO;
using System.Net;
using System.Threading;

namespace Workshop {
    // This endpoint is independent of application releases. Use one fixed raw
    // URL without redirects, credentials, local identifiers or configurable paths.
    internal sealed class ViseFeed {
        internal const string Url="https://raw.githubusercontent.com/zzXTion/PROJECT-OASIS/main/compatibility/vise-compatibility.json";
        internal const int Limit=192*1024;
        readonly string folder,cache,stamp;
        readonly Func<byte[]> download;
        internal ViseFeed(string home):this(home,Download){}
        internal ViseFeed(string home,Func<byte[]> fetch){
            folder=Path.Combine(home,"Updates");
            cache=Path.Combine(folder,"vise-compatibility.json");
            stamp=Path.Combine(folder,"vise-checked.txt");
            download=fetch;
        }
        static byte[] Download(){
            if((int)ServicePointManager.SecurityProtocol!=0&&(ServicePointManager.SecurityProtocol&SecurityProtocolType.Tls12)==0)
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create(Url);
            req.UserAgent="PROJECT-OASIS/"+Profile.BuildVersion;
            req.AllowAutoRedirect=false;
            req.Timeout=req.ReadWriteTimeout=12000;
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using(var timer=new Timer(_=>req.Abort(),null,12000,Timeout.Infinite))
            using(var res=(HttpWebResponse)req.GetResponse()){
                if(res.StatusCode!=HttpStatusCode.OK||res.ContentLength>Limit)throw new InvalidDataException();
                using(var stream=res.GetResponseStream())return Bounded(stream);
            }
        }
        static byte[] Bounded(Stream stream){
            using(var output=new MemoryStream()){
                var block=new byte[8192];
                int n;
                while((n=stream.Read(block,0,block.Length))!=0){
                    if(output.Length+n>Limit)throw new InvalidDataException();
                    output.Write(block,0,n);
                }
                return output.ToArray();
            }
        }
        static ViseCatalog.Snapshot Verify(byte[] data){
            return ViseCatalog.Parse(OasisUpdates.SignedBody(data,Limit));
        }
        internal ViseCatalog.Snapshot Read(){
            try{
                GarageFile.Safe(cache);
                if(File.Exists(cache))using(var stream=File.OpenRead(cache))return Verify(Bounded(stream));
            }catch(Exception){ /* Do not trust a partial, damaged or unsigned cache. */ }
            return ViseCatalog.BuiltIn;
        }
        void Save(string path,byte[] data){
            GarageFile.Safe(path);
            var tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".part");
            bool mine=false;
            try{
                using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    mine=true;file.Write(data,0,data.Length);file.Flush(true);
                }
                GarageFile.Safe(path);
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
                mine=false;
            }finally{if(mine)File.Delete(tmp);}
        }
        internal bool Refresh(){
            try{
                GarageFile.Make(folder);
                var gate=Path.Combine(folder,"vise-refresh.lock");
                GarageFile.Safe(gate);
                using(var held=new FileStream(gate,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                    GarageFile.Safe(stamp);
                    var age=DateTime.UtcNow-File.GetLastWriteTimeUtc(stamp);
                    if(age>=TimeSpan.Zero&&age<TimeSpan.FromHours(24))return false;
                    // Rate-limit unavailable/404 responses as well. Never replace
                    // the last verified snapshot on a failed or older response.
                    Save(stamp,new byte[]{1});
                    var data=download();
                    var next=Verify(data);
                    if(!next.Extends(Read()))return false;
                    Save(cache,data);
                    return true;
                }
            }catch(Exception){return false;}
        }
    }
}
