using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Overview {
    sealed partial class SettingsLayout {
        ListView list;
        Swatch sample;
        Label status;
        void DockPage(){
            var card=Card(55,208);
            Switch(card,"底部 Dock","仅显示已添加、正在运行且没有普通或最小化窗口的应用。",o.dockEnabled,"DockEnabled",v=>{o.dockEnabled=v;o.UpdateTrayTracking();sample.Invalidate();});
            sample=new Swatch{Bounds=Box(18,78,494,62),BackColor=card.BackColor};
            sample.Paint+=delegate(object sender,PaintEventArgs e){
                if(!o.dockEnabled||o.apps.Count==0){
                    TextRenderer.DrawText(e.Graphics,o.dockEnabled?"添加应用后可在这里预览排列":"Dock 已关闭",normal,sample.ClientRectangle,
                        sub,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;
                }
                int d=P(o.iconSize*2/3),step=d+P(13),n=Math.Min(o.apps.Count,sample.Width/step);
                int side=d*4/3;
                for(int i=0;i<n;i++)using(var sprite=DockStrip.Sprite(o.AppIcon(o.apps[i])))
                    e.Graphics.DrawImage(sprite,(sample.Width-n*step+step-side)/2+i*step,(sample.Height-side)/2,side,side);
            };
            card.Controls.Add(sample);
            Slider(card,142,"图标大小",o.iconSize,"DockSize",v=>{o.iconSize=v;sample.Invalidate();},true);
            TextAt(page,"应用列表",0,271,105,36,true);
            ButtonAt(page,"刷新",126,271,68).Click+=delegate{ReloadList();};
            ButtonAt(page,"从运行中添加",202,271,163,true).Click+=delegate{PickRunning();};
            ButtonAt(page,"选择 EXE",373,271,157).Click+=delegate{ChooseExe(null);};
            list=new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,BorderStyle=BorderStyle.None,
                AccessibleName="后台应用",Bounds=Box(0,315,530,146),AllowDrop=true,HeaderStyle=ColumnHeaderStyle.Nonclickable};
            page.Controls.Add(list);list.Columns.Add("应用",P(197));list.Columns.Add("状态",P(130));list.Columns.Add("点击行为",P(165));
            list.DoubleClick+=delegate{EditSelected();};
            list.ItemDrag+=delegate(object sender,ItemDragEventArgs e){list.DoDragDrop(((ListViewItem)e.Item).Index.ToString(),DragDropEffects.Move);};
            list.DragOver+=delegate(object sender,DragEventArgs e){if(e.Data.GetDataPresent(typeof(string)))e.Effect=DragDropEffects.Move;};
            list.DragDrop+=delegate(object sender,DragEventArgs e){
                var pt=list.PointToClient(new Point(e.X,e.Y));var dest=list.GetItemAt(pt.X,pt.Y);
                int from;if(!int.TryParse(e.Data.GetData(typeof(string)) as string,out from)||from<0||from>=o.apps.Count)return;
                var a=o.apps[from];o.apps.RemoveAt(from);o.apps.Insert(dest==null?o.apps.Count:dest.Index,a);o.SaveApps();
            };
            status=TextAt(page,"拖动排序，双击管理应用",0,468,286,36);
            ButtonAt(page,"测试点击",292,468,110).Click+=async delegate{
                var a=Selected();if(a==null)return;
                var feedback=status;bool tray=a.TrayAction;feedback.Text="正在执行…";
                bool ok=await o.Wake(a,f);
                if(feedback.IsDisposed)return;
                feedback.Text=tray?(ok?"已发送托盘点击":"未发送，请检查托盘图标或点击行为"):(ok?"已找到窗口":"未找到窗口");ReloadList();
            };
            ButtonAt(page,"管理应用…",410,468,120).Click+=delegate{EditSelected();};
            ReloadList();
        }
        DockApp Selected(){
            if(list.SelectedItems.Count==0){status.Text="请先选择一个应用";return null;}
            return (DockApp)list.SelectedItems[0].Tag;
        }
        void ReloadList(){
            if(list==null||list.IsDisposed)return;
            var selected=list.SelectedItems.Count==0?null:list.SelectedItems[0].Tag;
            sample.Invalidate();list.BeginUpdate();list.Items.Clear();
            var running=Processes(o.apps);var windows=AppWindows(false);
            foreach(var a in o.apps){
                HashSet<uint> ids;
                string state=running.TryGetValue(a.Path,out ids)?(ids.Any(windows.ContainsKey)?"已有窗口":"后台运行"):
                    System.IO.File.Exists(a.Path)?"未运行":"路径失效";
                var row=list.Items.Add(a.Name);row.Tag=a;row.SubItems.Add(state);row.SubItems.Add(methods[Array.IndexOf(methodIds,a.Method)]);
                row.Selected=selected==a;
            }
            list.EndUpdate();
        }
        Form Dialog(string title,int height){
            return new Form{Text=title,Icon=f.Icon,Font=normal,AutoScaleMode=AutoScaleMode.None,BackColor=Color.White,
                MaximizeBox=false,MinimizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,
                ClientSize=new Size(P(560),P(height)),ShowInTaskbar=false};
        }
        void EditSelected(){
            var a=Selected();if(a==null)return;
            using(var dialog=Dialog("管理后台应用",320)){
                TextAt(dialog,"显示名称",18,18,110,32,true);
                var name=new TextBox{Text=a.Name,MaxLength=80,Bounds=Box(144,20,392,32)};
                dialog.Controls.Add(name);
                name.TextChanged+=delegate{
                    string value=name.Text.Trim();
                    bool valid=value.Length>0&&!value.Contains("|");
                    name.ForeColor=valid?ink:Color.Firebrick;
                    if(valid&&value!=a.Name){a.Name=value;o.SaveApps();}
                };
                TextAt(dialog,"程序路径",18,64,110,32,true);
                var path=new TextBox{Text=a.Path,ReadOnly=true,Bounds=Box(144,66,292,32)};dialog.Controls.Add(path);
                ButtonAt(dialog,"更换",444,62,92).Click+=delegate{ChooseExe(a);path.Text=a.Path;};
                TextAt(dialog,"点击行为",18,110,110,32,true);
                var mode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Bounds=Box(144,112,392,32)};
                mode.Items.AddRange(methods);mode.SelectedIndex=Array.IndexOf(methodIds,a.Method);dialog.Controls.Add(mode);
                mode.SelectedIndexChanged+=delegate{a.Method=methodIds[mode.SelectedIndex];o.SaveApps();};
                TextAt(dialog,"托盘点击由应用自行处理，可能打开菜单或切换设置。优先按程序匹配图标，匹配失败时可将显示名称改为托盘提示首行。需要双击的应用可选“托盘左键双击”。“再次运行程序”会直接执行，可能打开新实例。",18,154,518,85);
                ButtonAt(dialog,"移除应用",18,260,130).Click+=delegate{o.apps.Remove(a);o.SaveApps();dialog.Close();};
                dialog.CancelButton=ButtonAt(dialog,"完成",416,260,120,true);
                dialog.ShowDialog(f);
            }
        }
        void ChooseExe(DockApp replace){
            using(var picker=new OpenFileDialog{Filter="应用程序 (*.exe)|*.exe",CheckFileExists=true,RestoreDirectory=true}){
                if(picker.ShowDialog(Form.ActiveForm)!=DialogResult.OK)return;
                var path=picker.FileName;
                if(!DockApp.ValidPath(path)||o.apps.Any(a=>a!=replace&&a.Matches(path))||String.Equals(path,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)){
                    MessageBox.Show("请选择未添加过的其他本地 EXE 文件。","Glance");return;
                }
                if(replace==null)o.apps.Add(new DockApp(path));
                else{replace.Path=path;replace.Exe=System.IO.Path.GetFileName(path);}
                o.SaveApps();
            }
        }
        void PickRunning(){
            using(var dialog=Dialog("从运行中添加",450)){
                TextAt(dialog,"搜索",16,14,62,32,true);
                var query=new TextBox{Bounds=Box(80,16,460,30)};dialog.Controls.Add(query);
                var view=new ListView{Bounds=Box(16,58,528,324),View=View.Details,FullRowSelect=true,CheckBoxes=true,HeaderStyle=ColumnHeaderStyle.Nonclickable};
                dialog.Controls.Add(view);view.Columns.Add("程序",P(180));view.Columns.Add("状态",P(93));view.Columns.Add("路径",P(380));
                var windows=AppWindows(false);
                var rows=Processes(null).Where(p=>!o.apps.Any(a=>a.Matches(p.Key))).Select(p=>new ListViewItem(new[]{
                    System.IO.Path.GetFileName(p.Key),p.Value.Any(windows.ContainsKey)?"已有窗口":"后台运行",p.Key}))
                    .OrderByDescending(row=>row.SubItems[1].Text=="后台运行").ThenBy(row=>row.Text).ToArray();
                view.Items.AddRange(rows);
                query.TextChanged+=delegate{
                    view.BeginUpdate();view.Items.Clear();
                    view.Items.AddRange(rows.Where(row=>row.SubItems[2].Text.IndexOf(query.Text,StringComparison.OrdinalIgnoreCase)>=0).ToArray());view.EndUpdate();
                };
                TextAt(dialog,"勾选要管理的应用，可多选。",16,395,302,36);
                dialog.CancelButton=ButtonAt(dialog,"取消",324,395,95);
                ButtonAt(dialog,"添加",430,395,110,true).Click+=delegate{
                    foreach(var row in rows)if(row.Checked)o.apps.Add(new DockApp(row.SubItems[2].Text));
                    o.SaveApps();dialog.Close();
                };
                dialog.ShowDialog(f);
            }
        }
    }
}
