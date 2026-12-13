using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace StarMD {
    public static partial class Probe {
        static string[] samples;
        static void PrepareBenchmark(string folder) {
            samples=Enumerable.Range(1,6).Select(i=>Path.Combine(folder,"样本 "+i+".md")).ToArray();
            var body=new StringBuilder();
            for(int i=0;i<72;i++){
                body.AppendLine("## "+i+" 章节\n");
                if(i<36) {
                    body.AppendLine("| 名称 | 数量 | 说明 |\n| --- | ---: | --- |");
                    for(int j=0;j<12;j++)body.AppendLine("| 物品 "+j+" | "+(i*j)+" | 表格里的文字和 **重点** |");
                    body.AppendLine();
                }
                body.AppendLine("> [!note] 笔记 "+i+"\n> 小结中包含 ==高亮== 和 $x^2 + "+i+"$。\n");
                if(i==36)body.AppendLine("### 6 日出时刻\n");
                for(int j=0;j<6;j++)body.AppendLine("第 "+i+" 节第 "+j+" 段。**粗体**、*斜体*。这段文字用于检查段落间距和窗口换行后的相对位置，测试从阅读切换到编辑时是否能回到原处。\n");
                if(i==44)body.AppendLine("周末旅行计划表，作为普通段落开头的定位文字。\n");
            }
            for(int i=0;i<samples.Length;i++)File.WriteAllText(samples[i],"# 笔记 "+i+"\n\n"+body,new UTF8Encoding(false));
            Log("fixture bytes="+new FileInfo(samples[0]).Length+" tabs="+samples.Length);
        }
        // PROCESS_MEMORY_COUNTERS_EX2, x64. Keep shared WebView mappings out of the sum.
        [StructLayout(LayoutKind.Sequential)]
        struct Memory {
            public uint cb,faults;
            public long peak,working,peakPaged,paged,peakNonPaged,nonPaged,pageFile,peakFile,commit,resident,shared;
        }
        [DllImport("psapi.dll",SetLastError=true)]
        static extern bool GetProcessMemoryInfo(IntPtr handle, ref Memory info,int length);
        static async Task SampleMemory(Window w,string label) {
            await Task.Delay(1250);
            var env=await Hub.env;
            var ids=env.GetProcessInfos().Select(x=>x.ProcessId).Concat(new[]{Process.GetCurrentProcess().Id}).Distinct().ToList();
            long total=0,commit=0;
            foreach(int id in ids)using(var p=Process.GetProcessById(id)){
                var m=new Memory{cb=(uint)Marshal.SizeOf(typeof(Memory))};
                if(!GetProcessMemoryInfo(p.Handle,ref m,(int)m.cb))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                total+=m.resident;commit+=m.commit;
            }
            var web=w.browser.CoreWebView2;
            string nodes=await web.CallDevToolsProtocolMethodAsync("Memory.getDOMCounters","{}");
            string heap=await web.CallDevToolsProtocolMethodAsync("Runtime.getHeapUsage","{}");
            Log(label+" processes="+ids.Count+" privateMiB="+(total/1048576.0).ToString("F1")+" commitMiB="+(commit/1048576.0).ToString("F1")+" "+nodes+" "+heap);
        }
        static async Task Benchmark(Window w) {
            await Js(w,"window.files="+Json.Encode(samples)+";\n"+Encoding.UTF8.GetString(Program.Bytes("benchmark.js")));
            await Check(w,"window.benchStage==='single'","single note",400);
            await SampleMemory(w,"single");
            await Js(w,"window.moreTabs()");
            await Check(w,"window.benchStage==='multiple'","all tabs",600);
            await SampleMemory(w,"multiple");
            await Js(w,"window.switchTest()");
            await Check(w,"window.benchStage==='done'","timings collected",400);
            Log("timings "+await Js(w,"window.benchResult"));
            await SampleMemory(w,"after");
            await Check(w,"!window._failure && probe.pages.every(p=>!p.dirty)","notes unchanged");
            Log("COMPLETE");
            w.Close();
        }
    }
}
