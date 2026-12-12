using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace StarMD {
    // These preferences are local to this PC. They never enter a device manifest.
    public sealed class SyncFolders {
        public const string Name="StarMDSync";
        public string folder;
        public sealed class Result {
            public List<string> paths=new List<string>();
            public int skipped;
            public bool create;
        }

        static string Config(string data) { return Path.Combine(data,"sync.json"); }
        static bool Named(string path) {return Vault.Eq.Equals(new DirectoryInfo(path).Name,Name);}
        static bool Valid(string path) {
            return !String.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) &&
                Vault.Eq.Equals(path,Path.GetFullPath(path)) && Named(path);
        }
        public static string Read(string data) {
            string path=Config(data);
            if(!File.Exists(path))return null;
            var saved=Json.Load<SyncFolders>(path);
            if(saved==null || (saved.folder!=null && !Valid(saved.folder)))
                throw new InvalidDataException("同步目录设置无效，请重新选择。");
            return saved.folder;
        }
        // Cloud Files placeholders can have the reparse attribute too. Accept a real
        // directory at the indicated path, but do not follow redirects out of the tree.
        static bool Direct(string path) {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)return true;
            using(var handle=Disk.Handle(path))return Vault.Eq.Equals(path,Disk.FinalPath(handle));
        }
        public static Result Search(string path,CancellationToken cancel) {
            var root=new DirectoryInfo(path);
            if(!root.Exists)throw new DirectoryNotFoundException("所选文件夹不可用。");
            var result=new Result();
            var todo=new Stack<string>();
            todo.Push(root.FullName);
            while(todo.Count!=0) {
                cancel.ThrowIfCancellationRequested();
                var dir=todo.Pop();
                if(Named(dir)) {result.paths.Add(dir.TrimEnd('\\','/'));continue;}
                string[] children;
                try {children=Directory.GetDirectories(dir);}
                catch(UnauthorizedAccessException) {if(dir==root.FullName)throw;result.skipped++;continue;}
                catch(IOException) {if(dir==root.FullName)throw;result.skipped++;continue;}
                foreach(string child in children) {
                    cancel.ThrowIfCancellationRequested();
                    try {
                        if(Direct(child)) todo.Push(child);
                        else result.skipped++;
                    } catch(UnauthorizedAccessException) {result.skipped++;}
                      catch(IOException) {result.skipped++;}
                }
            }
            result.paths.Sort(Vault.Eq);
            if(result.paths.Count==0) {
                string target=Path.Combine(root.FullName,Name);
                if(File.Exists(target) || Directory.Exists(target))
                    throw new IOException("StarMDSync 名称已被占用或无法访问，请直接选择一个可用的目录。");
                result.paths.Add(target);result.create=true;
            }
            return result;
        }

        // Only the chosen location is created, and only after Save is pressed.
        public static void Save(string data,string target,Result offered) {
            if(!String.IsNullOrEmpty(target)) {
                if(!Valid(target) || offered==null || !offered.paths.Contains(target,Vault.Eq))
                    throw new InvalidOperationException("请先选择同步目录。");
                if(!Directory.Exists(target)) {
                    if(!offered.create || !Directory.Exists(Path.GetDirectoryName(target)))
                        throw new DirectoryNotFoundException("目录已移动或暂时不可用，请重新选择。");
                    Directory.CreateDirectory(target);
                }
                if(!Direct(target))throw new IOException("请选择实际的 StarMDSync 目录，不能使用重定向链接。");
                // Verify write access before replacing an existing preference.
                var probe=Path.Combine(target,".starmd-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var f=new FileStream(probe,FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)) {
                    f.WriteByte(0);f.Flush(true);
                }
            }
            Json.Save(Config(data),new SyncFolders{folder=String.IsNullOrEmpty(target)?null:target});
        }
    }
}
