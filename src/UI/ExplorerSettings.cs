using System;
using System.Windows.Forms;
using System.Linq;

internal sealed partial class Overview {
    sealed partial class SettingsLayout {
        ComboBox Choices(Panel p,int x,int y,int width,int value,params string[] names){
            var box=new ComboBox{Bounds=Box(x,y,width,34),DropDownStyle=ComboBoxStyle.DropDownList};
            box.Items.AddRange(names);box.SelectedIndex=value;p.Controls.Add(box);return box;
        }
        void PreviewIcons(){
            var options=Card(52,148);
            var sample=Card(349,154);
            Action<int,string,bool,string,Action<bool>> option=(y,name,on,key,set)=>{
                var toggle=new ToggleSwitch{Text=name,AccessibleName=name,Checked=on,Bounds=Box(18,y,494,36)};
                toggle.CheckedChanged+=delegate{
                    set(toggle.Checked);Preferences.Save(key,toggle.Checked?1:0);sample.Invalidate();
                };
                options.Controls.Add(toggle);
            };
            option(8,"显示应用图标",o.showPreviewIcons,"PreviewIcons",v=>o.showPreviewIcons=v);
            option(55,"悬停或键盘选中时显示标题",o.showTitles,"PreviewTitles",v=>o.showTitles=v);
            option(102,"同一应用有多个窗口时显示色条",o.showMarkers,"WindowMarkers",v=>o.showMarkers=v);
            var card=Card(211,127);
            TextAt(card,"图标位置",18,10,185,36,true);
            var box=Choices(card,257,15,253,o.previewPosition,"底部居中悬浮","左下角内嵌","左下角悬浮");
            box.SelectedIndexChanged+=delegate{
                o.previewPosition=box.SelectedIndex;Preferences.Save("PreviewPosition",o.previewPosition);sample.Invalidate();
            };
            Slider(card,56,"图标大小",o.previewPixels,"PreviewPixels",v=>{o.previewPixels=v;sample.Invalidate();},true);
            sample.Paint+=delegate(object sender,PaintEventArgs e){
                var b=Box(143,10,244,102);
                using(var bg=new System.Drawing.Drawing2D.LinearGradientBrush(b,System.Drawing.Color.FromArgb(82,117,187),
                    System.Drawing.Color.FromArgb(32,49,92),35f))e.Graphics.FillRectangle(bg,b);
                var icon=IconPosition(b,P(o.previewPixels),o.previewPosition);
                if(o.showMarkers){
                    using(var path=Rounded(Box(155,22,24,5),P(5)))
                    using(var brush=new System.Drawing.SolidBrush(MarkerColor(0)))e.Graphics.FillPath(brush,path);
                }
                if(o.showTitles){
                    var r=Box(209,0,112,30);
                    r.Y=(o.showPreviewIcons?icon.Top:b.Bottom)-r.Height-P(6);
                    using(var path=Rounded(r,P(16)))
                    using(var brush=new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(220,28,31,39)))e.Graphics.FillPath(brush,path);
                    TextRenderer.DrawText(e.Graphics,"Glance 设置",normal,r,System.Drawing.Color.White,
                        TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                }
                if(o.showPreviewIcons)e.Graphics.DrawIcon(f.Icon,icon);
            };
        }
        void Grouping(){
            var main=Card(54,82);
            var style=Card(146,100);
            var hover=Card(256,152);
            var wheel=Card(418,82);
            TextAt(style,"分组样式",18,7,166,36,true);
            TextAt(style,"同一应用达到以下数量时分组",18,53,295,36,true);
            var count=new NumericUpDown{AccessibleName="分组窗口数",Minimum=2,Maximum=99,
                Value=o.groupCount,Bounds=Box(329,56,100,32),TextAlign=HorizontalAlignment.Right};
            style.Controls.Add(count);TextAt(style,"个窗口",443,53,78,36);
            count.ValueChanged+=delegate{
                o.groupCount=(int)count.Value;o.ForgetSlots();Preferences.Save("GroupCount",o.groupCount);
            };
            var open=GroupDelay(hover,71,"悬停后等待展开",o.groupDelay,"GroupDelay",v=>o.groupDelay=v);
            GroupDelay(hover,110,"移出后等待收拢",o.foldDelay,"FoldDelay",v=>o.foldDelay=v);
            Action sync=delegate{
                style.Enabled=hover.Enabled=o.groupEnabled;
                open.Enabled=o.autoExpand;
                wheel.Enabled=o.groupEnabled&&o.groupStyle==1;
            };
            Switch(main,"启用窗口分组","单按 Win 时按窗口数分组，标签页不计数。搜索和 Alt + Tab 不分组。",o.groupEnabled,"GroupEnabled",v=>{
                o.groupEnabled=v;o.StopGroupTimer();o.ForgetSlots();sync();
            });
            for(int i=1;i<=2;i++){
                int value=i;
                var radio=new RadioButton{Text=i==1?"卡片堆叠":"宫格组合",Tag=i,Checked=o.groupStyle==i,
                    Bounds=Box(i==1?222:382,7,128,36)};
                radio.CheckedChanged+=delegate{
                    if(!radio.Checked)return;
                    o.groupStyle=value;o.ForgetSlots();Preferences.Save("GroupStyle",value);sync();
                };
                style.Controls.Add(radio);
            }
            Switch(hover,"悬停自动展开","点击数量角标或选中后按空格也可以展开。",o.autoExpand,"GroupHover",v=>{
                o.autoExpand=v;sync();
            });
            Switch(wheel,"滚轮轮换卡片","仅适用于卡片堆叠。在堆叠上滚动可切换最前面的窗口。",o.wheelCards,"WheelCards",v=>o.wheelCards=v);
            sync();
        }
        NumericUpDown GroupDelay(Panel panel,int y,string name,int value,string key,Action<int> update){
            TextAt(panel,name,18,y,290,32,true);
            TextAt(panel,"毫秒",463,y,55,32);
            return NumberInput(panel,Box(329,y,120,32),name,value,key,update,false);
        }
        void Exclusions(){
            var add=Card(56,200);
            var kind=Choices(add,16,16,175,0,"程序名或完整路径","标题包含");
            var action=Choices(add,201,16,310,0,WindowRule.Names);
            var input=new TextBox{Bounds=Box(16,63,389,32),AccessibleName="程序或标题"};
            add.Controls.Add(input);
            var browse=ButtonAt(add,"选择文件",414,58,97);
            browse.Click+=delegate{
                using(var dialog=new OpenFileDialog{Filter="应用程序 (*.exe)|*.exe"}){
                    if(dialog.ShowDialog(f)==DialogResult.OK)input.Text=dialog.FileName;
                }
            };
            kind.SelectedIndexChanged+=delegate{input.Clear();browse.Enabled=kind.SelectedIndex==0;};
            var hint=TextAt(add,"",16,100,498,43);
            Action explain=delegate{
                hint.Text=new[]{"从概览、搜索和 Glance 的 Alt + Tab 列表中隐藏。","匹配窗口在前台时，Win 和 Alt + Tab 交给系统处理。","禁用实时预览，改用应用图标。","始终单独展示匹配的窗口。"}[action.SelectedIndex];
            };
            action.SelectedIndexChanged+=delegate{explain();};explain();
            var panel=Card(267,229);
            TextAt(panel,"已保存的规则",16,8,302,38,true);
            var list=new ListBox{Bounds=Box(16,55,495,155),HorizontalScrollbar=true,IntegralHeight=false};
            panel.Controls.Add(list);list.Items.AddRange(o.rules.ToArray());
            var remove=ButtonAt(panel,"移除规则",401,9,110);
            remove.Enabled=false;
            list.SelectedIndexChanged+=delegate{remove.Enabled=list.SelectedIndex>=0;};
            remove.Click+=delegate{
                int i=list.SelectedIndex;if(i<0)return;
                o.rules.RemoveAt(i);list.Items.RemoveAt(i);o.SaveRules();
            };
            var save=ButtonAt(add,"添加规则",391,148,120,true);
            TextAt(add,"例如 chrome.exe 或窗口标题中的关键词",16,146,365,40);
            save.Enabled=false;
            input.TextChanged+=delegate{save.Enabled=!String.IsNullOrWhiteSpace(input.Text);};
            save.Click+=delegate{
                var r=new WindowRule{pattern=input.Text.Trim(),title=kind.SelectedIndex==1,action=(Rule)(1<<action.SelectedIndex)};
                if(o.rules.Any(a=>a.action==r.action&&a.title==r.title&&String.Equals(r.pattern,a.pattern,StringComparison.OrdinalIgnoreCase)))return;
                o.rules.Add(r);o.SaveRules();list.SelectedIndex=list.Items.Add(r);input.Clear();
            };
        }
    }
}
