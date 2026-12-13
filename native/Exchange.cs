using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace StarMD {
    // Every device writes its own snapshot. No remote snapshot ever writes Markdown files.
    public class Exchange {
        readonly Vault v;
        readonly Dictionary<string,string> stamps=new Dictionary<string,string>(Vault.Eq);
        long retryAt;
        string lastOutput;
        public Exchange(Vault v) {this.v=v;}
        public void Select(string path,SyncFolders.Result offered) {
            SyncFolders.Save(v.folder,path,offered);
            v.sync=String.IsNullOrEmpty(path)?null:path;
            stamps.Clear();lastOutput=null;retryAt=0;
            v.exportPending=true;v.redraw=true;
            v.syncText=v.sync==null?"仅本机":"等待同步";
            Run(true);
        }
        static bool LocalMd(string p) {
            try {
                return !String.IsNullOrEmpty(p) && p.Length>3 && p[1]==':' && p[2]=='\\' &&
                    Disk.IsMD(p) && Vault.Eq.Equals(Disk.Full(p),p) && new DriveInfo(p.Substring(0,3)).DriveType==DriveType.Fixed;
            } catch {return false;}
        }
        void Import(Manifest m) {
            if(m.version!=1 || m.device==v.db.device) return;
            foreach(Shared r in m.files) {
                Guid id;
                if(r==null || !Guid.TryParseExact(r.uid,"N",out id) || !LocalMd(r.path) || !File.Exists(r.path) || r.hash==null || r.hash.Length!=64) continue;
                try {
                    if(Disk.HashFile(r.path)!=r.hash) continue;
                    Note n=v.ByUid(r.uid);
                    Note at=v.ByPath(r.path);
                    if(n!=null && !Vault.Eq.Equals(n.path,r.path)) {
                        if(File.Exists(n.path) || n.handle!=null || n.hash!=r.hash || at!=null) continue;
                    }
                    if(n!=null && at!=null && n!=at) continue;
                    if(n==null) n=at;
                    if(n==null) n=v.ImportNew(r);
                    else {
                        if(n.handle!=null && n.hash!=r.hash) continue;
                        if(n.missing || n.fid!=Disk.Id(r.path) || !Vault.Eq.Equals(n.path,r.path)) {
                            v.Attach(n,r.path,Disk.Id(r.path),Disk.Stamp(r.path));
                        }
                        n.hash=r.hash;
                        if(n.handle==null && n.uid!=r.uid && (r.born<n.born || (r.born==n.born && String.CompareOrdinal(r.uid,n.uid)<0))) v.ChangeUid(n,r);
                    }
                    bool updated=false;
                    int before;
                    if(r.count>=0 && (!n.others.TryGetValue(m.device,out before) || before<r.count)) {n.others[m.device]=r.count; updated=true;}
                    if(r.last>n.last) {n.last=r.last; updated=true;}
                    if(r.tagged>n.tagged && r.category!=null && r.category.Length<=48) {
                        n.tagged=r.tagged;n.category=r.category;
                        if(n.category!="" && !v.db.categories.Contains(n.category)) v.db.categories.Add(n.category);
                        updated=true;
                    }
                    if(r.positioned>n.positioned && n.handle==null) {
                        n.positioned=r.positioned; n.cursor=Math.Max(0,r.cursor); n.scroll=Math.Max(0,r.scroll);
                        n.ratio=Math.Max(0,Math.Min(1,r.ratio)); n.reading=r.reading; n.anchor=r.anchor; updated=true;
                    }
                    if(updated) {v.Touch(false);v.redraw=true;}
                } catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
        }
        public void Run(bool force=false) {
            if(v.sync==null) return;
            var old=v.syncText;
            try {
                if(!Directory.Exists(v.sync))throw new DirectoryNotFoundException();
                string mine=Path.Combine(v.sync,v.db.device+".json");
                long now=Vault.Now();
                if(force || now>retryAt) {stamps.Clear(); retryAt=now+120000;}
                int failed=0;
                foreach(string p in Directory.GetFiles(v.sync,"*.json")) {
                    if(Vault.Eq.Equals(mine,p)) continue;
                    Guid id;
                    if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(p),"N",out id)) continue;
                    try {
                        string s=Disk.Stamp(p), prev;
                        if(stamps.TryGetValue(p,out prev) && s==prev) continue;
                        var m=Json.Load<Manifest>(p);
                        if(m!=null && m.device==id.ToString("N")) {Import(m);stamps[p]=s;}
                    } catch {failed++;}
                }
                if(v.exportPending || !File.Exists(mine) || force) {
                    var m=new Manifest {device=v.db.device};
                    foreach(var n in v.db.notes.Where(x=>!x.missing && x.hash!="" && LocalMd(x.path))) {
                        m.files.Add(new Shared {uid=n.uid,path=n.path,hash=n.hash,born=n.born,count=n.count,
                            category=n.category,tagged=n.tagged,last=n.last,positioned=n.positioned,cursor=n.cursor,reading=n.reading,ratio=n.ratio,scroll=n.scroll,anchor=n.anchor});
                    }
                    string output=Json.Encode(m);
                    if(output!=lastOutput || !File.Exists(mine)) {
                        Disk.Write(mine,new System.Text.UTF8Encoding(false).GetBytes(output),true);lastOutput=output;
                    }
                    v.exportPending=false;
                }
                v.syncText=failed>0?"部分索引待重试":"StarMDSync";
            } catch(Exception) {v.syncText="同步暂不可用";}
            if(old!=v.syncText) v.redraw=true;
        }
    }
}

