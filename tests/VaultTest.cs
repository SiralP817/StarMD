using System;
using System.IO;
using System.Linq;
using System.Text;
using StarMD;
class VaultTest {
    static int ok;
    static void Check(bool b,string label) {
        if(!b)throw new Exception("FAIL: "+label);
        Console.WriteLine("PASS "+label);ok++;
    }
    static void Locations(string root) {
        var data=Path.Combine(root,"localState");
        var share=Directory.CreateDirectory(Path.Combine(root,"自选同步父目录")).FullName;
        var first=new Vault(data);
        var exchange=new Exchange(first);
        exchange.Run(true);
        first.Flush();
        Check(first.sync==null && !File.Exists(Path.Combine(data,"sync.json")),"fresh install stays local");
        Check(!first.db.settings.syncFolds && !Json.Decode<Settings>("{\"size\":17}").syncFolds,"fresh and legacy settings keep outline independent");
        Check(first.db.settings.zoom==100 && Json.Decode<Settings>("{\"size\":17}").zoom==100,"legacy and fresh vaults start at 100 percent");
        Check(Json.Decode<Settings>("{\"zoom\":12}").zoom==50 && Json.Decode<Settings>("{\"zoom\":200}").zoom==150,"document zoom is limited to 50-150 percent");
        first.db.settings.zoom=117;
        first.db.settings.syncFolds=true;first.Touch(false);first.Flush();
        Check(new Vault(data).db.settings.syncFolds,"linked heading folds preference survives restart");
        Check(new Vault(data).db.settings.zoom==117,"document zoom survives restart");
        var cancel=System.Threading.CancellationToken.None;
        var created=SyncFolders.Search(share,cancel);
        string dir=Path.Combine(share,"StarMDSync");
        Check(created.create && created.paths.Single()==dir && !Directory.Exists(dir),"folder discovery does not create before save");
        exchange.Select(dir,created);
        var mine=Path.Combine(dir,first.db.device+".json");
        Check(File.Exists(mine) && Directory.GetFiles(dir).Length==1 && SyncFolders.Read(data)==dir,"save creates one sync folder and one device manifest");
        Check(new Vault(data).sync==dir,"selected path survives restart");
        var direct=SyncFolders.Search(dir+Path.DirectorySeparatorChar,cancel);
        Check(!direct.create && direct.paths.Single()==dir && !Directory.Exists(Path.Combine(dir,"StarMDSync")),"direct selection avoids nested StarMDSync");
        var deep=Directory.CreateDirectory(Path.Combine(root,"nested","文件集合","笔记","StarMDSync")).FullName;
        var fromTop=SyncFolders.Search(Path.Combine(root,"nested"),cancel);
        Check(!fromTop.create && fromTop.paths.Single()==deep,"recursive matching finds existing directory");
        var other=Directory.CreateDirectory(Path.Combine(root,"nested","另外一份","StarMDSync")).FullName;
        var several=SyncFolders.Search(Path.Combine(root,"nested"),cancel);
        Check(!several.create && several.paths.Count==2 && several.paths.Contains(other) && several.paths.Contains(deep),"multiple candidates returned for explicit selection");
        bool blocked=false;
        try {exchange.Select(Path.Combine(share,"wrong","StarMDSync"),several);}catch(InvalidOperationException){blocked=true;}
        Check(blocked && first.sync==dir && SyncFolders.Read(data)==dir,"reject unlisted targets and retain previous setting");
        var before=Disk.Stamp(mine);
        exchange.Select(deep,several);
        var deepMine=Path.Combine(deep,first.db.device+".json");
        Check(first.sync==deep && File.Exists(deepMine)&& Disk.Stamp(mine)==before && Directory.GetFiles(other).Length==0,"switch writes only chosen location and keeps previous index");
        var moved=deep+"-offline";
        Directory.Move(deep,moved);
        exchange.Run(true);
        Check(!Directory.Exists(deep) && first.syncText=="同步暂不可用","temporarily unavailable folder never recreated");
        Directory.Move(moved,deep);
        exchange.Run(true);
        Check(first.syncText=="StarMDSync","sync resumes when folder returns");
        exchange.Select("",null);
        Check(first.sync==null && new Vault(data).sync==null && File.Exists(deepMine),"local-only preference persists and preserves synced files");
        var collision=Directory.CreateDirectory(Path.Combine(root,"collision")).FullName;
        File.WriteAllText(Path.Combine(collision,"StarMDSync"),"保留");
        blocked=false;
        try {SyncFolders.Search(collision,cancel);}catch(IOException){blocked=true;}
        Check(blocked && File.ReadAllText(Path.Combine(collision,"StarMDSync"))=="保留","name collision never overwrites an existing file");
        var old=Directory.CreateDirectory(Path.Combine(root,"迁移","Vault同步")).FullName;
        var owner=new Vault(Path.Combine(root,"previousVersion"),old);
        var paper=Path.Combine(root,"migration.md");
        File.WriteAllText(paper,"# 旧笔记");
        var prior=owner.Track(paper);owner.Open(prior,true);owner.Position(prior,2,46,.4,true);prior.Release();
        new Exchange(owner).Run(true);owner.Flush();
        var renamed=Path.Combine(root,"迁移","StarMDSync");
        Directory.Move(old,renamed);
        var reader=new Vault(Path.Combine(root,"anotherDevice"));
        new Exchange(reader).Select(renamed,SyncFolders.Search(Path.Combine(root,"迁移"),cancel));
        Check(reader.Find(prior.uid).cursor==2 && reader.Find(prior.uid).total==1 && reader.Find(prior.uid).reading,"renamed v1.0.0 folder preserves UID, count and reading position");
    }
    static void WikiPaths(string root) {
        var vault=new Vault(Path.Combine(root,"wiki-index"));
        var home=Directory.CreateDirectory(Path.Combine(root,"wiki")).FullName;
        var drafts=Directory.CreateDirectory(Path.Combine(root,"草稿")).FullName;
        var archive=Directory.CreateDirectory(Path.Combine(root,"归档")).FullName;
        string source=Path.Combine(home,"起点.md"),one=Path.Combine(drafts,"手记.md"),two=Path.Combine(archive,"手记.md"),local=Path.Combine(home,"手记.md");
        foreach(string file in new[]{source,one,two,local})File.WriteAllText(file,"# "+file);
        var note=vault.Track(source);
        vault.Track(one);
        Check(vault.WikiPath(note,"手记.md")==local,"wiki link prefers local note even before indexing");
        var outer=vault.Track(Path.Combine(home,"手记.md"));
        Check(vault.WikiPath(outer,"草稿/手记.md")==one,"wiki link resolves the indexed folder suffix");
        Check(vault.WikiPath(outer,"起点.md")==source,"same folder link keeps the original path");
        var other=vault.Track(two);
        Check(vault.WikiPath(other,"起点.md")==source,"unique indexed name works across folders");
        string index=Path.Combine(root,"入口.md");
        File.WriteAllText(index,"[[手记]]");
        var entry=vault.Track(index);
        bool ambiguous=false;
        try {vault.WikiPath(entry,"手记.md");}catch(IOException e){ambiguous=e.Message.Contains("同名");}
        Check(ambiguous,"ambiguous wiki link requests a folder instead of choosing a note");
        Check(vault.WikiPath(entry,"归档/手记.md")==two,"explicit relative path resolves ambiguity");
        foreach(string invalid in new[]{"../草稿/手记.md","file.txt",source,"不存在.md"}) {
            bool failed=false;
            try {vault.WikiPath(note,invalid);}catch(IOException){failed=true;}
            Check(failed,"wiki rejects "+(invalid==source?"absolute path":invalid));
        }
        Check(Directory.GetFiles(home).Length==2,"missing wiki link creates no new file");
    }
    static void Main(string[] args) {
        string root=Path.GetFullPath(args[0]);
        Directory.CreateDirectory(root);
        Locations(root);
        WikiPaths(root);
        string a=Path.Combine(root,"a"), b=Path.Combine(root,"b"), od=Path.Combine(root,"exchange"), vault=Path.Combine(root,"folder");
        Directory.CreateDirectory(vault);Directory.CreateDirectory(od);
        string p=Path.Combine(vault,"空 格.MD"),txt=Path.Combine(vault,"fake.txt"),moved=Path.Combine(root,"文件夹外.md");
        string s="# 标题\r\n\r\n**粗体**";
        File.WriteAllText(p,s,new UTF8Encoding(true));File.WriteAllText(txt,s);
        var v=new Vault(a,od); v.db.roots.Add(vault);v.Scan();
        Check(v.db.notes.Count==1 && !Disk.IsMD(txt) && !Disk.IsMD("a.mdx"),"md-only");
        var n=v.db.notes.Single();var uid=n.uid;
        Check(File.ReadAllText(p)==s && Directory.GetFiles(vault).Length==2,"no frontmatter or sidecars");
        v.Open(n,true);v.Position(n,8,96,0.35,true,new SourceAnchor{first=2,last=2,part=.41,gap=0});v.Tag(n,"写作");
        v.Save(n,n.hash,"# 标题\n\n**粗体**\n\n修订");
        Check(File.ReadAllBytes(p).Take(3).SequenceEqual(new byte[]{239,187,191}) && File.ReadAllText(p)==s+"\r\n\r\n修订","UTF8 BOM and CRLF save");
        File.Move(p,moved);
        v.Save(n,n.hash,"移出文件夹后编辑");
        Check(n.path==moved && n.uid==uid && !File.Exists(p) && File.ReadAllText(moved)=="移出文件夹后编辑","open handle follows move outside vault and saves");
        n.Release();v.Flush();
        v=new Vault(a,od);n=v.Find(uid);
        Check(n.count==1 && n.scroll==96 && n.cursor==8 && n.reading && n.category=="写作","restart history, reading position and category");
        Check(n.anchor!=null && n.anchor.first==2 && n.anchor.part==.41,"source line and relative block position survive restart");
        var renamed=Path.Combine(root,"重命名.md");File.Move(moved,renamed);v.Scan();
        Check(n.path==renamed && !n.missing && n.uid==uid,"offline rename");
        var elsewhere=Path.Combine(root,"未索引文件夹");
        Directory.CreateDirectory(elsewhere);
        var offline=Path.Combine(elsewhere,"移动后.md");
        File.Move(renamed,offline);
        v.Scan();Check(n.path==offline && n.uid==uid,"offline move into unrelated directory by NTFS file index");
        renamed=offline;
        var copy=Path.Combine(vault,"copy.md");File.Copy(renamed,copy);v.Scan();
        Check(v.Track(copy).uid!=uid,"identical copy receives independent UID");
        var x=new Exchange(v);x.Run(true);v.Flush();
        var v2=new Vault(b,od);var x2=new Exchange(v2);x2.Run(true);
        var r=v2.Find(uid);
        Check(r.path==renamed && r.total==1 && r.cursor==8 && r.category=="写作" && r.reading,"device B exact path & digest imports");
        Check(r.anchor!=null && r.anchor.first==2 && r.anchor.part==.41,"matching device receives source position");
        v2.Open(r,true);v2.Position(r,4,21,.1,false);r.Release();x2.Run(true);
        x.Run(true);x.Run(true);
        Check(n.cursor==4 && !n.reading && n.total==2,"two-way metadata, no double counting");
        Check(n.anchor==null,"a later legacy position clears the old source anchor");
        File.WriteAllText(renamed,"外部编辑");
        var c=new Vault(Path.Combine(root,"c"),od);new Exchange(c).Run(true);
        Check(c.db.notes.All(q=>q.path!=renamed),"same path different bytes skipped");
        v.Open(n,true);
        File.WriteAllText(renamed,"新外部文件");
        bool fail=false;try {v.Save(n,n.hash,"cannot overwrite");}catch(InvalidOperationException){fail=true;}
        Check(fail && File.ReadAllText(renamed)=="新外部文件","concurrent modification safely rejected");
        v.Open(n,false);n.Release();
        var remote=Path.Combine(vault,"another.md");File.Move(renamed,remote);
        var d=new Vault(Path.Combine(root,"d"),od);new Exchange(d).Run(true);
        Check(!File.Exists(renamed) && d.db.notes.All(q=>q.uid!=uid),"missing path skipped without restoring originals");
        v.Scan();
        Check(n.path==remote && n.uid==uid,"move between folders while closed");
        File.Delete(remote);File.WriteAllText(remote,"不同内容，占用旧路径");
        v.Scan(); Check(n.missing && v.Track(remote).uid!=uid,"replacement with same filename not conflated");
        var bad=Path.Combine(root,"bad.md");File.WriteAllText(bad,"不同内容");
        fail=false;try{v.Relocate(n,bad);}catch(IOException){fail=true;}
        Check(fail && n.missing,"manual relink refuses mismatch");
        File.WriteAllText(bad,"新外部文件");var candidate=v.Track(bad);
        Check(v.MoveCandidate(candidate)==n,"unique missing byte match offered before opening");
        v.Relocate(n,bad);
        Check(!n.missing && n.path==bad && n.uid==uid,"manual cross-volume style relink by digest");
        var utf=Path.Combine(root,"utf.md");File.WriteAllText(utf,"段落\n第二行",Encoding.Unicode);
        var wide=v.Track(utf);v.Open(wide,true);v.Save(wide,wide.hash,"新段\n第二行");wide.Release();
        Check(wide.encoding=="UTF-16 LE" && File.ReadAllText(utf)=="新段\n第二行","UTF16 LE roundtrip");
        v.Flush(); var restored=new Vault(a,null);Check(restored.db.notes.Select(q=>q.uid).Distinct().Count()==restored.db.notes.Count,"unique UID after reload");
        Console.WriteLine("TOTAL "+ok);
    }
}
