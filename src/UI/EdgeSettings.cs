using System;
using System.Windows.Forms;

internal sealed partial class Overview {
    sealed partial class SettingsLayout {
        void SaveEdge(){
            Preferences.Save("EdgeEnabled",o.edgeEnabled?1:0);
            Preferences.Save("EdgeWifi",o.edgeWifi?1:0);
            Preferences.Save("EdgeVolume",o.edgeVolume?1:0);
            Preferences.Save("EdgeSide",o.edgeSide);
            Preferences.Save("EdgeAlign",o.edgeAlign);
        }
        void EdgePage(){
            var main=Card(54,86);
            var layout=Card(152,126);
            TextAt(layout,"停靠位置",18,12,200,38,true);
            TextAt(layout,"图标对齐",18,69,200,38,true);
            var side=Choices(layout,260,17,248,o.edgeSide,"顶部","底部","左侧","右侧");
            side.AccessibleName="停靠位置";
            var align=Choices(layout,260,74,248,o.edgeAlign,"起始","居中","末端");
            align.AccessibleName="图标对齐";
            bool updating=false;
            Action sync=delegate{
                updating=true;
                align.Items[0]=o.edgeSide<2?"靠左":"靠上";
                align.Items[2]=o.edgeSide<2?"靠右":"靠下";
                align.SelectedIndex=o.edgeAlign;
                updating=false;
            };
            sync();
            align.SelectedIndexChanged+=delegate{if(!updating){o.edgeAlign=align.SelectedIndex;SaveEdge();}};
            side.SelectedIndexChanged+=delegate{o.edgeSide=side.SelectedIndex;sync();SaveEdge();};
            var wifi=Card(290,83);
            var volume=Card(383,83);
            var hint=TextAt(page,"右键点击图标打开对应设置。按 Esc 收起面板。",18,469,495,30);
            hint.Font=small;
            Action<bool> enable=delegate(bool on){
                o.edgeEnabled=on;
                layout.Enabled=wifi.Enabled=volume.Enabled=hint.Enabled=on;
            };
            Switch(main,"显示边缘状态栏","仅在 Glance 概览中显示，保留 Windows 原生托盘。",
                o.edgeEnabled,"EdgeEnabled",enable);
            Switch(wifi,"Wi-Fi","绿点表示已连接，红点表示近期连接失败，灰点表示未连接。",
                o.edgeWifi,"EdgeWifi",v=>o.edgeWifi=v);
            Switch(volume,"音量","滚轮调节音量并显示面板，每格 2%。点击喇叭静音，点击色点切换设备。",
                o.edgeVolume,"EdgeVolume",v=>o.edgeVolume=v);
            enable(o.edgeEnabled);
        }
    }
}
