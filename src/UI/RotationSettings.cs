using System;
using System.Windows.Forms;

internal sealed partial class Overview {
    sealed partial class SettingsLayout {
        void RotationPage(){
            var main=Card(56,94);
            TextAt(main,"自动更换桌面壁纸",18,10,300,34,true);
            var toggle=new ToggleSwitch{Bounds=Box(363,10,148,34),AccessibleName="自动更换桌面壁纸",Checked=o.rotationEnabled};
            main.Controls.Add(toggle);
            TextAt(main,"更换 Windows 桌面壁纸，概览选择跟随系统时同步更新。",18,48,496,30);
            var source=Card(162,114);
            TextAt(source,"图片文件夹",18,10,280,36,true);
            var choose=ButtonAt(source,"选择文件夹…",380,10,132);
            var path=TextAt(source,"",18,49,494,26);
            path.AutoEllipsis=true;
            TextAt(source,"随机选取文件夹中的图片，不包含子文件夹。",18,77,494,26);
            var timing=Card(288,90);
            TextAt(timing,"更换间隔",18,10,260,34,true);
            TextAt(timing,"最短 5 分钟，最长 12 小时。",18,48,300,30);
            var minutes=new NumericUpDown{Bounds=Box(350,31,105,30),Minimum=5,Maximum=720,
                Value=o.rotationMinutes,AccessibleName="更换间隔（分钟）"};
            timing.Controls.Add(minutes);
            TextAt(timing,"分钟",466,26,46,32);
            var run=Card(390,84);
            var status=TextAt(run,"",18,12,344,60);
            var next=ButtonAt(run,"立即换一张",380,24,132);
            Action update=delegate{
                bool ready=o.rotationFolder.Length>0;
                path.Text=ready?o.rotationFolder:"尚未选择文件夹";
                next.Enabled=o.rotationEnabled&&ready&&!o.rotating;
                status.Text=!ready?"请先选择图片文件夹。":!o.rotationEnabled?"轮换已关闭，保留当前壁纸。":o.rotationStatus;
            };
            o.RotationChanged+=update;
            main.Disposed+=delegate{o.RotationChanged-=update;};
            update();
            Func<bool> browse=delegate{
                using(var dialog=new FolderBrowserDialog{Description="选择桌面壁纸文件夹",SelectedPath=o.rotationFolder,ShowNewFolderButton=false}){
                    if(dialog.ShowDialog(f)!=DialogResult.OK)return false;
                    o.ConfigureRotation(toggle.Checked,dialog.SelectedPath,(int)minutes.Value);
                    return true;
                }
            };
            choose.Click+=delegate{browse();};
            toggle.CheckedChanged+=delegate{
                if(toggle.Checked&&o.rotationFolder.Length==0){
                    if(!browse())toggle.Checked=false;
                }else o.ConfigureRotation(toggle.Checked,o.rotationFolder,(int)minutes.Value);
            };
            minutes.ValueChanged+=delegate{o.ConfigureRotation(toggle.Checked,o.rotationFolder,(int)minutes.Value);};
            next.Click+=delegate{o.RotateWallpaper();};
        }
    }
}
