using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DeskForma
{
    public class Memo
    {
        public string Id=Guid.NewGuid().ToString("N"), Title="", Body="";
        public bool Pinned;
        public DateTime Updated;
        internal Memo Copy() {return (Memo)MemberwiseClone();}
        internal string Label {get {return String.IsNullOrWhiteSpace(Title) ? (Id.Length==0 ? "桌面便签" : "未命名便签") : Title;}}
    }

    sealed partial class Studio
    {
        readonly Dictionary<Tile,Window> notebookPages=new Dictionary<Tile,Window>();
        internal static string NoteSavedLabel(DateTime updated)
        {
            if(updated==DateTime.MinValue) return "本地自动保存";
            var local=updated.ToLocalTime();
            return "已保存 · "+local.ToString(local.Date==DateTime.Today ? "HH:mm:ss" : "yyyy/MM/dd HH:mm");
        }
        internal void NoteToTask(string title,string body)
        {
            var firstLine=body.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            var proposed=String.IsNullOrWhiteSpace(title) ? firstLine : title;
            var name=V.Ask("从便签添加待办",proposed.Length>90 ? proposed.Substring(0,90) : proposed);
            if(!String.IsNullOrWhiteSpace(name)) {AddTask(name,body);SaveNow();}
        }

        internal void OpenNotebook(Tile tile)
        {
            Window existing;
            if(notebookPages.TryGetValue(tile,out existing)) {existing.Activate();return;}
            Grid canvas;
            var window=V.PlannerWindow("我的便签",850,630,out canvas);
            var primary=new Memo {Id="",Title=tile.NoteTitle,Body=tile.Note,Pinned=tile.NotePinned,Updated=tile.NoteUpdated};
            var current=tile.Memos.FirstOrDefault(m=>m.Id==tile.ActiveMemoId) ?? primary;
            var rail=new DockPanel();
            var header=new DockPanel {Margin=new Thickness(0,0,0,10)};
            var list=new StackPanel();
            var edit=new DockPanel();
            var titleField=V.Input("");
            var textField=V.Input("",true);
            bool loading=false,pending=false;
            Action loadEditor=null,renderList=null,persistDraft=null,renderActions=null,saveDraft=null;
            TextBox search;
            var searchBox=PlannerLook.Search("搜索便签标题或正文",out search);
            var add=V.ActionIcon("\uE710","新建便签",V.Accent,()=>{
                var memo=new Memo {Updated=DateTime.Now};
                tile.Memos.Insert(0,memo);current=memo;
                loadEditor();renderList();titleField.Focus();
                persistDraft();
            });
            add.Width=34;add.Margin=new Thickness(0,0,0,0);
            DockPanel.SetDock(add,Dock.Right);header.Children.Add(add);
            header.Children.Add(searchBox);V.DockTop(rail,header);
            rail.Children.Add(PlannerLook.Scroll(list));

            var tools=new DockPanel {Margin=new Thickness(0,0,0,10)};
            var pin=V.FormButton("置顶",()=>{
                current.Pinned=!current.Pinned;persistDraft();renderList();renderActions();
            },false);
            var desktop=V.FormButton("显示到卡片",()=>{
                tile.ActiveMemoId=current.Id;Changed();SaveNow();Refresh(Kind.Note);renderList();renderActions();
            },false);
            var remove=V.ActionIcon("\uE74D","删除便签",V.Accent,()=>{
                if(current==primary || !V.Confirm("删除便签",current.Label,"删除")) return;
                tile.Memos.Remove(current);
                if(current.Id==tile.ActiveMemoId) tile.ActiveMemoId="";
                current=primary;Changed();SaveNow();loadEditor();renderList();Refresh(Kind.Note);
            });
            var buttons=new StackPanel {Orientation=Orientation.Horizontal};
            buttons.Children.Add(pin);buttons.Children.Add(desktop);buttons.Children.Add(remove);
            tools.Children.Add(buttons);V.DockTop(edit,tools);
            titleField.FontSize=18;titleField.FontWeight=FontWeights.SemiBold;
            titleField.MaxLength=160;titleField.MinHeight=44;titleField.Padding=new Thickness(11,7,11,5);
            System.Windows.Automation.AutomationProperties.SetName(titleField,"便签标题");
            var titleLabel=V.Text("标题",14,V.Soft);titleLabel.Margin=new Thickness(0,0,0,4);V.DockTop(edit,titleLabel);
            V.DockTop(edit,titleField);
            var bodyLabel=V.Text("正文",14,V.Soft);bodyLabel.Margin=new Thickness(0,10,0,4);V.DockTop(edit,bodyLabel);

            var footer=new DockPanel {Margin=new Thickness(0,10,0,0)};
            var status=V.Text(NoteSavedLabel(current.Updated),13,PlannerLook.Green);
            var actions=V.Actions();actions.Margin=new Thickness(0);
            actions.Children.Add(V.FormButton("转为待办",()=>NoteToTask(current.Title,current.Body),false));
            actions.Children.Add(V.FormButton("保存便签",()=>saveDraft(),true));
            DockPanel.SetDock(actions,Dock.Right);footer.Children.Add(actions);footer.Children.Add(status);V.DockBottom(edit,footer);
            textField.MinHeight=55;
            textField.FontSize=16;textField.Padding=new Thickness(11);
            System.Windows.Automation.AutomationProperties.SetName(textField,"便签正文");
            edit.Children.Add(textField);
            PlannerLook.Split(canvas,PlannerLook.Surface(rail,"#F2F0FA"),PlannerLook.Surface(edit),1,2.25);

            titleField.TextChanged+=delegate {persistDraft();};
            textField.TextChanged+=delegate {persistDraft();};
            search.TextChanged+=delegate {renderList();};
            var onSave=new Action<bool>(success=>{
                if(!pending) return;
                pending=!success;
                status.Text=success ? NoteSavedLabel(current.Updated) : "保存失败，正在重试";
                status.Foreground=V.Brush(success ? PlannerLook.Green : PlannerLook.Coral);
                if(success) {renderList();Refresh(Kind.Note);}
            });
            SaveCompleted+=onSave;
            window.Closed+=delegate {SaveCompleted-=onSave;notebookPages.Remove(tile);};
            window.Closing+=(s,e)=>{if(pending && !SaveNow()) e.Cancel=true;};
            window.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.S && (Keyboard.Modifiers&ModifierKeys.Control)!=0)
                {e.Handled=true;saveDraft();}
            };

            loadEditor=()=>{
                if(current==primary)
                {
                    primary.Title=tile.NoteTitle;primary.Body=tile.Note;
                    primary.Pinned=tile.NotePinned;primary.Updated=tile.NoteUpdated;
                }
                loading=true;titleField.Text=current.Title;textField.Text=current.Body;
                loading=false;renderActions();
                status.Text=pending ? "正在保存…" : NoteSavedLabel(current.Updated);
                status.Foreground=V.Brush(pending ? V.Soft : PlannerLook.Green);
            };
            window.Activated+=delegate {
                if(current==primary && primary.Updated!=tile.NoteUpdated ||
                    current!=primary && (titleField.Text!=current.Title || textField.Text!=current.Body))
                {loadEditor();renderList();}
            };
            persistDraft=()=>{
                if(loading) return;
                current.Title=titleField.Text;current.Body=textField.Text;current.Updated=DateTime.Now;
                if(current==primary)
                {
                    tile.Note=current.Body;tile.NoteTitle=current.Title;
                    tile.NoteUpdated=current.Updated;tile.NotePinned=current.Pinned;
                }
                pending=true;status.Text="正在保存…";status.Foreground=V.Brush(V.Soft);Changed();
            };
            saveDraft=()=>{
                if(SaveNow()) {status.Text=NoteSavedLabel(current.Updated);status.Foreground=V.Brush(PlannerLook.Green);Refresh(Kind.Note);}
            };
            renderActions=()=>{
                pin.Content=V.Text(current.Pinned ? "取消置顶" : "置顶",14,V.Ink);
                desktop.IsEnabled=tile.ActiveMemoId!=current.Id;
                remove.IsEnabled=current!=primary;
            };
            renderList=()=>{
                list.Children.Clear();
                var query=search.Text.Trim();
                var records=new[]{primary}.Concat(tile.Memos).Where(m=>query.Length==0 ||
                    m.Label.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0 ||
                    m.Body.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0);
                foreach(var memo in records.OrderByDescending(m=>m.Pinned).ThenByDescending(m=>m.Updated))
                {
                    var row=new StackPanel {Margin=new Thickness(3,4,3,5)};
                    var label=PlannerLook.Heading((memo.Pinned ? "◆  " : "")+memo.Label,14);row.Children.Add(label);
                    var preview=memo.Body.Replace('\r',' ').Replace('\n',' ').Trim();
                    row.Children.Add(V.Text(preview.Length==0 ? "空白便签" : preview,13,V.Soft));
                    if(memo.Id==tile.ActiveMemoId) row.Children.Add(V.Text("桌面显示中",12,V.Accent));
                    var button=V.Button(row,()=>{current=memo;loadEditor();renderList();},memo.Label,memo==current ? "#E9E3F7" : "#FFFFFF");
                    button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    button.Margin=new Thickness(0,0,0,6);list.Children.Add(button);
                }
                if(list.Children.Count==0) list.Children.Add(V.Text("没有匹配的便签",13,V.Soft));
            };
            notebookPages.Add(tile,window);
            loadEditor();renderList();V.ShowPage(window);
        }
    }
}
