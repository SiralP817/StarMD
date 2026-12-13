using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;
using System.Globalization;

namespace StarMD {
    public static class Json {
        public static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 128 }; }
        public static string Encode(object o) { return Serializer().Serialize(o); }
        public static T Decode<T>(string s) { return Serializer().Deserialize<T>(s); }
        public static T Load<T>(string path) { return Decode<T>(File.ReadAllText(path, Encoding.UTF8)); }
        public static void Save(string path, object o) { Disk.Write(path, new UTF8Encoding(false).GetBytes(Encode(o)), true); }
    }

    public static class Disk {
        [StructLayout(LayoutKind.Sequential)]
        struct Info {
            public uint attrs, cl, ch, al, ah, wl, wh, vol, high, low, links, ih, il;
        }
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle f, out Info info);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr attr, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern uint GetFinalPathNameByHandle(SafeFileHandle f, StringBuilder path, uint length, uint flags);
        [StructLayout(LayoutKind.Sequential)]
        struct FileId {public uint size,kind;public ulong value,reserved;}
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern SafeFileHandle OpenFileById(SafeFileHandle volume, ref FileId id, uint access, uint share, IntPtr sec, uint flags);
        public static bool Usable(string path) {
            return IsMD(path) && path.IndexOf(@"\$Recycle.Bin\",StringComparison.OrdinalIgnoreCase)<0 && File.Exists(path);
        }
        // NTFS can resolve an offline rename without crawling the drive.
        public static string MovedPath(string old,string fid) {
            if(fid==null || fid.Length!=40 || old.StartsWith(@"\\"))return null;
            ulong fileIndex;
            if(!ulong.TryParse(fid.Substring(8,16),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out fileIndex))return null;
            var id=new FileId {size=24,kind=0,value=fileIndex};
            using(var root=Handle(Path.GetPathRoot(old))) {
                if(root.IsInvalid)return null;
                using(var handle=OpenFileById(root,ref id,0,7,IntPtr.Zero,0x02000000)) {
                    if(handle.IsInvalid || Id(handle)!=fid)return null;
                    var path=FinalPath(handle);
                    return Usable(path) && Id(path)==fid ? path : null;
                }
            }
        }

        public static bool IsMD(string path) {
            return !String.IsNullOrWhiteSpace(path) && String.Equals(Path.GetExtension(path), ".md", StringComparison.OrdinalIgnoreCase)
                && !Path.GetFileName(path).Contains(":") && Path.GetFileNameWithoutExtension(path).Length > 0;
        }
        public static string Full(string path) {
            if (!IsMD(path)) throw new InvalidDataException("只支持扩展名为 .md 的 Markdown 文件。");
            return Path.GetFullPath(path);
        }
        public static SafeFileHandle Handle(string path) {
            return CreateFile(path, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        }
        public static string Id(SafeFileHandle h) {
            Info s;
            if (h==null || h.IsInvalid || h.IsClosed || !GetFileInformationByHandle(h,out s) || (s.ih==0 && s.il==0)) return "";
            return s.vol.ToString("x8") + s.ih.ToString("x8") + s.il.ToString("x8") + s.ch.ToString("x8") + s.cl.ToString("x8");
        }
        public static string Id(string path) { using(var h=Handle(path)) return Id(h); }
        public static string FinalPath(SafeFileHandle h) {
            if (h==null || h.IsClosed || h.IsInvalid) return null;
            var sb=new StringBuilder(32768);
            uint len=GetFinalPathNameByHandle(h,sb,32768,0);
            if (len==0 || len>=32768) return null;
            var p=sb.ToString();
            if (p.StartsWith(@"\\?\UNC\")) return @"\\"+p.Substring(8);
            return p.StartsWith(@"\\?\") ? p.Substring(4) : p;
        }
        public static string Hash(byte[] b) {
            using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","");
        }
        public static string HashFile(string path) {
            using (var f=new FileStream(path, FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using (var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","");
        }
        public static string Stamp(string path) {
            var f=new FileInfo(path);
            return f.Length+"-"+f.LastWriteTimeUtc.Ticks;
        }
        public static void Write(string path, byte[] data, bool json=false, string expected=null) {
            var tmp=Path.Combine(Path.GetDirectoryName(path), ".sp-"+Guid.NewGuid().ToString("N")+".tmp");
            try {
                using(var s = new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    s.Write(data,0,data.Length); s.Flush(true);
                }
                if (expected!=null && (!File.Exists(path) || HashFile(path)!=expected)) throw Conflict();
                if(File.Exists(path)) {
                    if (!json && expected==null) throw new IOException("这个名称已存在，请选择其他文件名。");
                    File.Replace(tmp,path,null,true);
                } else {
                    if(expected!=null) throw Conflict();
                    File.Move(tmp,path);
                }
            } finally { if(File.Exists(tmp)) File.Delete(tmp); }
        }
        public static InvalidOperationException Conflict() { return new InvalidOperationException("磁盘文件已变化或移走。为保护两份内容，已暂停保存。"); }
        public static string Decode(byte[] b, out string encoding, out string eol) {
            Encoding enc; int offset=0;
            if(b.Length>=3 && b[0]==239 && b[1]==187 && b[2]==191) {enc=new UTF8Encoding(true,true);offset=3;encoding="UTF-8 BOM";}
            else if(b.Length>=2 && b[0]==255 && b[1]==254) {enc=new UnicodeEncoding(false,true,true);offset=2;encoding="UTF-16 LE";}
            else if(b.Length>=2 && b[0]==254 && b[1]==255) {enc=new UnicodeEncoding(true,true,true);offset=2;encoding="UTF-16 BE";}
            else {enc=new UTF8Encoding(false,true);encoding="UTF-8";}
            string s;
            try {s=enc.GetString(b,offset,b.Length-offset);}
            catch(DecoderFallbackException) {throw new InvalidDataException("无法安全解码此文件。请先将它转换为 UTF-8 或带 BOM 的 UTF-16。");}
            if(s.IndexOf('\0')>=0) throw new InvalidDataException("检测到二进制内容，未打开。");
            eol=s.Contains("\r\n")?"CRLF":s.Contains("\r")?"CR":"LF";
            return s.Replace("\r\n","\n").Replace('\r','\n');
        }
        public static byte[] Encode(string s,string encoding,string eol) {
            Encoding enc;
            if (encoding=="UTF-16 LE" || encoding=="UTF-16 BE") enc=new UnicodeEncoding(encoding=="UTF-16 BE",true,true);
            else enc=new UTF8Encoding(encoding=="UTF-8 BOM",true);
            s=s.Replace("\r\n","\n").Replace('\r','\n');
            if(eol=="CRLF") s=s.Replace("\n","\r\n"); else if(eol=="CR") s=s.Replace("\n","\r");
            return enc.GetPreamble().Concat(enc.GetBytes(s)).ToArray();
        }
    }

    public class Settings {
        public string font="Microsoft YaHei UI", background="#181818", foreground="#ffffff", accent="#e5bd78", blue="#85b6f8", gray="#a3a3a3";
        public int size=17, interval=2000, width=248;
        int scale=100;
        public int zoom { get { return scale; } set { scale=Math.Max(50,Math.Min(150,value)); } }
        public string sort="recent";
        public bool side=true, syncFolds=false;
    }
    // One-based source lines plus a position inside their rendered block. No note text.
    public class SourceAnchor {
        public int first,last;
        public double part,gap;
    }
    public class Shared {
        public string uid="", path="", hash="", category="";
        public long born, last, tagged, positioned;
        public int cursor, count;
        public double scroll, ratio;
        public SourceAnchor anchor;
        public bool reading;
    }
    public class Note:Shared {
        public string fid="", stamp="";
        public bool missing;
        public Dictionary<string,int> others=new Dictionary<string,int>();
        [ScriptIgnore] public SafeFileHandle handle;
        [ScriptIgnore] public string encoding="UTF-8",eol="LF";
        [ScriptIgnore] public int total {get{return count+others.Values.Sum();}}
        public object View() {return new {uid,path,category,last,cursor,scroll,ratio,reading,anchor,missing,count=total};}
        public void Hold() {
            Release();
            handle=Disk.Handle(path);
        }
        public void Release() {if(handle!=null) handle.Dispose(); handle=null;}
    }
    public class Manifest {
        public int version=1;
        public string device="";
        public List<Shared> files=new List<Shared>();
    }
    public class Database {
        public string device=Guid.NewGuid().ToString("N");
        public Settings settings=new Settings();
        public List<Note> notes=new List<Note>();
        public List<string> roots=new List<string>();
        public List<string> categories=new List<string>();
    }
    public class Vault {
        public Database db;
        public string folder,index,sync;
        public string syncText="仅本机", warning="";
        public bool changed, exportPending, redraw;
        public static readonly StringComparer Eq=StringComparer.OrdinalIgnoreCase;
        public static long Now() {return (DateTime.UtcNow.Ticks-621355968000000000L)/10000L;}
        readonly Dictionary<string,Note> paths=new Dictionary<string,Note>(Eq), ids=new Dictionary<string,Note>(), uids=new Dictionary<string,Note>();
        public Note ImportNew(Shared r) {return Add(r.path,Disk.Id(r.path),Disk.Stamp(r.path),r.hash,r);}
        public void ChangeUid(Note n,Shared r) {
            if(uids.ContainsKey(r.uid)) return;
            uids.Remove(n.uid); n.uid=r.uid; n.born=r.born; uids.Add(n.uid,n);Touch();redraw=true;
        }
        public Vault(string data):this(data,null) {
            try {
                sync=SyncFolders.Read(data);
                if(sync!=null)syncText="等待同步";
            } catch(Exception) {syncText="请重选同步目录";}
        }
        public Vault(string data,string exchange) {
            folder=data; Directory.CreateDirectory(folder); index=Path.Combine(folder,"vault.json"); sync=exchange;
            db=File.Exists(index)?Json.Load<Database>(index):new Database();
            if(db==null || db.notes==null || db.settings==null) throw new InvalidDataException("索引异常，未覆盖原有数据。");
            foreach(Note n in db.notes) {
                if(n.uid=="" || uids.ContainsKey(n.uid)) throw new InvalidDataException("索引中存在重复 UID。");
                uids.Add(n.uid,n); if(!n.missing) paths[n.path]=n;
                if(n.fid!="") ids[n.fid]=n;
            }
            if(sync!=null) syncText="等待同步";
            if(!File.Exists(index)) Touch(false);
        }
        public void Touch(bool share=true) { changed=true; if(share) exportPending=true; }
        public Note Find(string uid) {Note n; if(!uids.TryGetValue(uid??"",out n)) throw new IOException("没有找到这条文件记录。"); return n;}
        public string WikiPath(Note source,string relative) {
            string path=(relative??"").Replace('/','\\');
            if(!Disk.IsMD(path) || Path.IsPathRooted(path) || path.Contains(":") || path.Split('\\').Contains(".."))
                throw new IOException("内链仅支持本地 Markdown 笔记。");
            string folder=Path.GetDirectoryName(source.path).TrimEnd('\\')+"\\";
            string local=Disk.Full(Path.Combine(folder,path));
            if(!local.StartsWith(folder,StringComparison.OrdinalIgnoreCase))throw new IOException("内链路径无效。");
            if(File.Exists(local))return local;
            var matches=db.notes.Where(n=>!n.missing && n.path.EndsWith("\\"+path,StringComparison.OrdinalIgnoreCase) && File.Exists(n.path)).Take(2).ToArray();
            if(matches.Length==1)return matches[0].path;
            if(matches.Length>1)throw new IOException("有多篇同名笔记，请在内链中加上文件夹名。");
            throw new IOException("未找到内链笔记 "+path);
        }
        public Note ByPath(string path) {Note n;paths.TryGetValue(path,out n);return n;}
        public Note ByUid(string uid) {Note n;uids.TryGetValue(uid,out n);return n;}
        public object State() {
            return new { notes=db.notes.Select(n=>n.View()).ToArray(), categories=db.categories,roots=db.roots,settings=db.settings,syncDir=sync,syncText,warning };
        }
        public void Flush() {
            if(changed) { Json.Save(index,db); changed=false; }
        }
        public void Attach(Note n,string p,string fid,string stamp) {
            Note x;
            if (n.path!="" && paths.TryGetValue(n.path,out x) && x==n) paths.Remove(n.path);
            if (n.fid!="" && ids.TryGetValue(n.fid,out x) && x==n) ids.Remove(n.fid);
            if(paths.TryGetValue(p,out x) && x!=n) {x.missing=true;paths.Remove(p);}
            n.path=p; n.fid=fid; n.stamp=stamp; n.missing=false;
            paths[p]=n; if(fid!="") ids[fid]=n;
            Touch(); redraw=true;
        }
        Note Add(string p,string fid,string stamp,string hash,Shared peer=null) {
            Note n=new Note {uid=peer==null?Guid.NewGuid().ToString("N"):peer.uid,born=peer==null?Now():peer.born,hash=hash};
            if(uids.ContainsKey(n.uid)) throw new InvalidDataException("该 UID 已绑定另一个路径。");
            uids.Add(n.uid,n); db.notes.Add(n); Attach(n,p,fid,stamp);
            return n;
        }
        public Note Track(string path,string digest=null) {
            string p=Disk.Full(path), fid=Disk.Id(p), stamp=Disk.Stamp(p);
            Note n=null, at;
            paths.TryGetValue(p,out at);
            if(fid!="" && ids.TryGetValue(fid,out n)) {
                if(!Eq.Equals(n.path,p) && File.Exists(n.path) && Disk.Id(n.path)==fid) {
                    // Multiple hard links are a single physical document.
                    return n;
                }
                if(n.path!=p || n.missing) Attach(n,p,fid,n.stamp);
            } else if(at!=null && at.fid==fid) n=at;
            if(n==null && at!=null) {
                // Some editors atomically replace the disk object. Reuse only on a byte match.
                if(digest==null) digest=Disk.HashFile(p);
                if(at.hash!="" && at.hash==digest) {n=at; Attach(n,p,fid,stamp);}
            }
            if(n==null) {
                if(digest==null) digest=Disk.HashFile(p);
                var exact=db.notes.FirstOrDefault(q=>q.missing && Eq.Equals(q.path,p) && q.hash==digest);
                if (exact!=null) {n=exact; Attach(n,p,fid,stamp);}
                else n=Add(p,fid,stamp,digest);
            }
            if(n.handle!=null && digest==null)return n;
            if(stamp!=n.stamp || n.hash=="" || digest!=null) {
                string h=digest??Disk.HashFile(p);
                if(n.stamp!=stamp || n.hash!=h) {n.stamp=stamp; n.hash=h; Touch(); }
            }
            return n;
        }
        public bool Resolve(Note n,bool search) {
            if(File.Exists(n.path) && Disk.Id(n.path)==n.fid) {
                if(n.missing) Attach(n,n.path,n.fid,n.stamp); return true;
            }
            var target=Disk.FinalPath(n.handle);
            if(Disk.Usable(target) && n.fid!="" && Disk.Id(target)==n.fid) {
                Attach(n,target,n.fid,n.stamp); return true;
            }
            if(search && n.fid!="") {
                string moved=Disk.MovedPath(n.path,n.fid);
                if(moved!=null) {Attach(n,moved,n.fid,n.stamp);return true;}
                var dir=Path.GetDirectoryName(n.path);
                foreach(var p in Children(dir,false)) {
                    if(Disk.Id(p)==n.fid) {Attach(n,p,n.fid,n.stamp); return true;}
                }
            }
            if(!n.missing) {n.missing=true; if(paths.ContainsKey(n.path) && paths[n.path]==n) paths.Remove(n.path); Touch();redraw=true;}
            return false;
        }
        public static IEnumerable<string> Children(string root,bool recurse) {
            var stack=new Stack<string>(); stack.Push(root);
            var visited=new HashSet<string>(Eq);
            while(stack.Count>0) {
                string dir=stack.Pop(); string[] files;
                try {
                    if(!Directory.Exists(dir)) continue;
                    if(recurse) {
                        string id=Disk.Id(dir); if(!visited.Add(id==""?dir:id)) continue;
                        foreach(var child in Directory.GetDirectories(dir)) {
                            try {
                                if((File.GetAttributes(child)&FileAttributes.ReparsePoint)!=0) {
                                    using(var h=Disk.Handle(child)) {
                                        string actual=Disk.FinalPath(h);
                                        if(!Eq.Equals(actual,child)) continue;
                                    }
                                }
                                stack.Push(child);
                            } catch(IOException) {} catch(UnauthorizedAccessException) {}
                        }
                    }
                    files=Directory.GetFiles(dir,"*.md");
                } catch(IOException) {continue;} catch(UnauthorizedAccessException) {continue;}
                foreach(string f in files) if(Disk.IsMD(f)) yield return f;
            }
        }
        public void Scan() {
            int skipped=0;
            foreach(var n in db.notes.ToArray()) {
                try { if(Resolve(n,true) && (Disk.Stamp(n.path)!=n.stamp || n.hash=="") && n.handle==null) Track(n.path); }
                catch(IOException) {skipped++;} catch(UnauthorizedAccessException) {skipped++;}
            }
            foreach(string root in db.roots) {
                if(!Directory.Exists(root)) {skipped++;continue;}
                foreach(string f in Children(root,true)) {
                    try { Track(f); } catch(IOException) {skipped++;} catch(UnauthorizedAccessException) {skipped++;}
                }
            }
            warning=skipped==0?"":skipped+" 项暂时无法访问";
        }
        public void Relocate(Note n,string path) {
            string p=Disk.Full(path); string id=Disk.Id(p), hash=Disk.HashFile(p);
            if(Resolve(n,true) && !Eq.Equals(p,n.path)) throw new IOException("原文件仍在，不能将副本合并到原记录。");
            if((id=="" || id!=n.fid) && (n.hash=="" || n.hash!=hash)) throw new IOException("文件标识和内容均不匹配，未更改记录。");
            Note other;
            if(paths.TryGetValue(p,out other) && other!=n) {
                if(other.handle!=null || other.total!=0 || other.category!="") throw new IOException("目标已有独立的阅读记录，无法自动合并。");
                uids.Remove(other.uid);db.notes.Remove(other);
                if(other.fid!="") ids.Remove(other.fid);
            }
            Attach(n,p,id,Disk.Stamp(p)); n.hash=hash;
            if(n.handle!=null) n.Hold();
        }
        public Note MoveCandidate(Note target) {
            if(target.total!=0 || target.category!="" || target.handle!=null || target.hash=="")return null;
            // Different volumes have unrelated file IDs. Ambiguous matches stay separate.
            var matches=db.notes.Where(q=>q!=target && q.count>0 && q.handle==null && q.hash==target.hash &&
                !Eq.Equals(q.path,target.path) && !Resolve(q,true)).Take(2).ToList();
            return matches.Count==1?matches[0]:null;
        }
        public object Open(Note n,bool count) {
            if(!Resolve(n,true)) throw new FileNotFoundException("文件已移动，请从历史页重新定位。");
            byte[] bytes=File.ReadAllBytes(n.path);
            string body=Disk.Decode(bytes,out n.encoding,out n.eol);
            n.hash=Disk.Hash(bytes); n.stamp=Disk.Stamp(n.path);
            if(count) {n.last=Now();n.count++;}
            n.Hold(); Touch();redraw=true;
            return new {note=n.View(),text=body,hash=n.hash,encoding=n.encoding,eol=n.eol};
        }
        public object Save(Note n,string expected,string text) {
            if(n.handle==null || !Resolve(n,true)) throw Disk.Conflict();
            if((File.GetAttributes(n.path)&FileAttributes.ReadOnly)!=0) throw new IOException("文件为只读，请另存为新文件。");
            var bytes=Disk.Encode(text,n.encoding,n.eol);
            string hash=Disk.Hash(bytes);
            if(Disk.HashFile(n.path)!=expected) throw Disk.Conflict();
            if(hash!=expected) Disk.Write(n.path,bytes,false,expected);
            Attach(n,n.path,Disk.Id(n.path),Disk.Stamp(n.path)); n.Hold(); n.hash=hash;
            return new {hash,path=n.path};
        }
        public void Tag(Note n,string category) {
            category=category.Trim();
            if(category.Length>48) throw new ArgumentException("分类名称不能超过 48 个字符。");
            if(category!="" && !db.categories.Contains(category)) db.categories.Add(category);
            if(n!=null) {n.category=category;n.tagged=Now();}
            Touch();redraw=true;
        }
        public void Position(Note n,int cursor,double scroll,double ratio,bool reading,SourceAnchor anchor=null) {
            n.cursor=Math.Max(0,cursor); n.scroll=Math.Max(0,scroll); n.ratio=Math.Max(0,Math.Min(1,ratio));
            n.anchor=anchor;
            n.reading=reading; n.positioned=Now(); Touch();
        }
    }
}

