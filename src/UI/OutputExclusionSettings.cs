using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Overview {
    sealed partial class SettingsLayout {
        void ManageOutputs(){
            using(var dialog=new Form{Text="排除音频设备",StartPosition=FormStartPosition.CenterParent,
                AutoScaleMode=AutoScaleMode.None,Font=normal,BackColor=Color.White,ShowInTaskbar=false,
                ClientSize=new Size(P(532),P(408)),FormBorderStyle=FormBorderStyle.FixedDialog,
                MaximizeBox=false,MinimizeBox=false,Icon=f.Icon})
            using(var dots=new ImageList{ImageSize=new Size(P(18),P(26)),ColorDepth=ColorDepth.Depth32Bit}){
                TextAt(dialog,"勾选后，设备将从音量和蓝牙面板中隐藏。",18,10,496,30,true);
                TextAt(dialog,"取消勾选即可恢复。更改自动保存，不影响 Windows 的声音设置。",18,41,496,26).Font=small;
                var list=new ListView{Bounds=Box(18,80,496,253),View=View.Details,
                    HeaderStyle=ColumnHeaderStyle.Nonclickable,BorderStyle=BorderStyle.FixedSingle,
                    CheckBoxes=true,FullRowSelect=true,MultiSelect=false,ShowItemToolTips=true,
                    HideSelection=false,AccessibleName="排除音频设备",SmallImageList=dots,ForeColor=ink};
                list.Columns.Add("设备名称",P(280));list.Columns.Add("类型",P(94));list.Columns.Add("状态",P(94));
                dialog.Controls.Add(list);
                var summary=TextAt(dialog,"",18,345,182,42);
                var clear=ButtonAt(dialog,"全部恢复",205,349,105);
                var refresh=ButtonAt(dialog,"刷新",320,349,87);
                var done=ButtonAt(dialog,"完成",417,349,97,true);
                done.DialogResult=DialogResult.OK;
                dialog.CancelButton=done;
                bool updating=false;
                var excluded=o.excludedOutputs;
                Action sync=delegate{
                    clear.Enabled=excluded.Count>0;
                    summary.Text="已排除 "+excluded.Count+" 台设备";
                };
                list.ItemChecked+=delegate(object sender,ItemCheckedEventArgs e){
                    var row=e.Item.Tag as OutputExclusions.Row;
                    if(updating||row==null||dialog.Disposing||dialog.IsDisposed)return;
                    excluded.Set(row.key,row.name,e.Item.Checked);sync();
                };
                Action load=async delegate{
                    if(updating)return;
                    updating=true;list.Enabled=refresh.Enabled=clear.Enabled=false;
                    summary.Text="正在读取设备…";
                    var outputs=new List<EdgeDevices.Output>();
                    var bluetooth=new List<EdgeDevices.Output>();
                    bool failed=false;
                    try{
                        await Task.Run(()=>{
                            try{bluetooth=EdgeDevices.Outputs(true);}catch(Exception){failed=true;}
                            try{outputs=EdgeDevices.Outputs();}catch(Exception){failed=true;}
                        });
                        if(dialog.IsDisposed||!dialog.Visible)return;
                        list.BeginUpdate();
                        try{
                            list.Items.Clear();dots.Images.Clear();
                            foreach(var row in excluded.Catalog(outputs,bluetooth)){
                                var item=new ListViewItem(row.name){Tag=row,ToolTipText=row.name,Checked=excluded.Contains(row.key)};
                                if(row.slot>=0){
                                    using(var icon=new Bitmap(P(18),P(26))){
                                        using(var g=Graphics.FromImage(icon))
                                        using(var brush=new SolidBrush(MarkerColor(row.slot))){
                                            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                                            g.FillEllipse(brush,P(3),P(7),P(12),P(12));
                                        }
                                        item.ImageIndex=dots.Images.Count;
                                        dots.Images.Add(icon);
                                    }
                                }
                                item.SubItems.Add(row.kind);item.SubItems.Add(row.state);
                                list.Items.Add(item);
                            }
                        }finally{list.EndUpdate();}
                        sync();
                        if(failed)summary.Text="部分设备读取失败";
                        else if(list.Items.Count==0)summary.Text="没有可用设备";
                    }finally{
                        updating=false;
                        if(!dialog.IsDisposed)list.Enabled=refresh.Enabled=true;
                    }
                };
                clear.Click+=delegate{
                    updating=true;
                    excluded.Clear();
                    foreach(ListViewItem item in list.Items)item.Checked=false;
                    updating=false;sync();
                };
                refresh.Click+=delegate{load();};
                dialog.Shown+=delegate{load();};
                dialog.ShowDialog(f);
            }
        }
    }
}