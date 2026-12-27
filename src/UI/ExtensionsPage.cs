using System;
using System.Windows.Forms;

internal sealed partial class Overview {
    internal readonly TaskbarExtension taskbar=new TaskbarExtension();
    void ResetTaskbar(){taskbar.Set(0);}
    sealed partial class SettingsLayout {
        void TaskbarSwitch(int y,string name,string hint,int bit){
            var card=Card(y,82);
            var toggle=new ToggleSwitch{Text=name,AccessibleName=name,Checked=(o.taskbar.Choices&bit)!=0,
                Bounds=Box(18,10,494,34),Enabled=TaskbarExtension.Supported()};
            toggle.CheckedChanged+=delegate{
                int old=o.taskbar.Choices;
                o.taskbar.Set(toggle.Checked?old|bit:old&~bit);
            };
            card.Controls.Add(toggle);
            TextAt(card,hint,18,46,495,30).Font=small;
        }
        void TaskbarPage(){
            TaskbarSwitch(54,"隐藏开始按钮","将应用图标移到原按钮位置，保留开始菜单和键盘快捷键。",TaskbarExtension.Start);
            TaskbarSwitch(146,"隐藏显示桌面按钮","隐藏任务栏末端的按钮，仍可按 Win + D 显示桌面。",TaskbarExtension.Desktop);
            var info=Card(238,129);
            TextAt(info,"适用于 Windows 10 经典任务栏。请勿与 7+ 同时启用。",18,8,494,29).Font=small;
            TextAt(info,"关闭对应选项或退出 Glance 可恢复按钮。",18,40,494,29).Font=small;
            var state=TextAt(info,"",18,75,380,38,true);
            state.Name="TaskbarStatus";
            var retry=ButtonAt(info,"重试",407,75,103);
            retry.Click+=delegate{o.taskbar.Apply();};
            bool supported=TaskbarExtension.Supported();
            Action refresh=delegate{

                state.Text=supported||o.taskbar.Choices==0?o.taskbar.Status:"应用失败 · 需要 Windows 10 x64 19041–19045";
                state.ForeColor=o.taskbar.Choices==0?sub:o.taskbar.Failed||!supported?
                    System.Drawing.Color.Firebrick:System.Drawing.Color.FromArgb(28,119,89);
                retry.Visible=supported&&o.taskbar.Failed;
            };
            o.taskbar.Changed+=refresh;
            state.Disposed+=delegate{o.taskbar.Changed-=refresh;};
            refresh();
        }
    }
}