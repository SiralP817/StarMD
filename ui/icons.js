import {createElement,PanelLeft,Plus,FolderOpen,Search,Settings2,History,ListTree,Files,RefreshCw,ArrowDownWideNarrow,ChevronDown,ChevronUp,X,FolderPlus,PenLine,BookOpen,Ellipsis,Home,FileText,FilePlus2,Folder,Tag,Tags,Layers,FolderSearch,FileQuestion,Hash,Clock3,Bold,Italic,Strikethrough,Code,SquareCode,Link,Image,TextQuote,List,ListOrdered,ListChecks,Minus,Heading,ChevronsUpDown,Undo2,Redo2,Copy,Scissors,ClipboardPaste,ExternalLink,PanelTopOpen,Check,TriangleAlert,CheckCheck,ChevronRight,FileSearch,Unlink,Save,PinOff,ArrowUpRight,HardDrive,MousePointerClick} from 'lucide'
const lib={panel:PanelLeft,plus:Plus,folderOpen:FolderOpen,search:Search,settings:Settings2,history:History,outline:ListTree,files:Files,sync:RefreshCw,sort:ArrowDownWideNarrow,down:ChevronDown,up:ChevronUp,x:X,folderPlus:FolderPlus,pen:PenLine,book:BookOpen,more:Ellipsis,home:Home,file:FileText,new:FilePlus2,folder:Folder,tag:Tag,tags:Tags,layers:Layers,system:FolderSearch,missing:FileQuestion,hash:Hash,clock:Clock3,bold:Bold,italic:Italic,strike:Strikethrough,inline:Code,block:SquareCode,link:Link,image:Image,quote:TextQuote,list:List,number:ListOrdered,task:ListChecks,rule:Minus,heading:Heading,choose:ChevronsUpDown,undo:Undo2,redo:Redo2,copy:Copy,cut:Scissors,paste:ClipboardPaste,show:ExternalLink,transfer:PanelTopOpen,check:Check,alert:TriangleAlert,saved:CheckCheck,right:ChevronRight,locate:FileSearch,unlink:Unlink,save:Save,unroot:PinOff,open:ArrowUpRight,disk:HardDrive,mouse:MousePointerClick}
import {Maximize,Minimize,Sigma,Lightbulb,Info,NotebookPen,CircleHelp,CircleCheck,Quote,FlaskConical,ClipboardList,Bug,CircleX} from 'lucide'
Object.assign(lib,{math:Sigma,tip:Lightbulb,info:Info,note:NotebookPen,question:CircleHelp,success:CircleCheck,cite:Quote,example:FlaskConical,summary:ClipboardList,bug:Bug,failure:CircleX})
lib.maximize=Maximize
lib.minimize=Minimize
const cache={}
export function icon(k) {
  if(cache[k])return cache[k]
  const svg=createElement(lib[k]||Hash)
  svg.setAttribute('class','l')
  svg.setAttribute('aria-hidden','true')
  return cache[k]=svg.outerHTML
}
export function icons(el=document){el.querySelectorAll('[data-i]').forEach(n=>{n.innerHTML=icon(n.dataset.i);if(n.title)n.setAttribute('aria-label',n.title)})}

