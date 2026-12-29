using System;
using System.Windows.Forms;

internal sealed partial class Overview {
    sealed partial class SettingsLayout {
        void SaveEdge(){
            Preferences.Save("EdgeEnabled",o.edgeEnabled?1:0);
            Preferences.Save("EdgeWifi",o.edgeWifi?1:0);
            Preferences.Save("EdgeVolume",o.edgeVolume?1:0);
            Preferences.Save("EdgeBluetooth",o.edgeBluetooth?1:0);
            Preferences.Save("EdgeSide",o.edgeSide);
            Preferences.Save("EdgeAlign",o.edgeAlign);
        }
        void EdgePage(){
            var main=Card(54,54);
            var layout=Card(116,86);
            TextAt(layout,"停靠位置",18,4,200,36,true);
            TextAt(layout,"图标对齐",18,48,200,36,true);
            var side=Choices(layout,260,8,248,o.edgeSide,"顶部","底部","左侧","右侧");
            side.AccessibleName="停靠位置";
            var align=Choices(layout,260,52,248,o.edgeAlign,"起始","居中","末端");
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
            var wifi=Card(210,74);
            var volume=Card(292,74);
            var bluetooth=Card(374,74);
            var exclude=ButtonAt(page,"排除设备…",391,458,139);
            exclude.AccessibleName="排除音频设备";
            var hint=TextAt(page,"右键图标打开系统设置，按 Esc 收起面板。",4,458,378,36);
            hint.Font=small;
            Action updateCount=delegate{
                int n=o.excludedOutputs.Count;
                exclude.Text=n==0?"排除设备…":"排除设备 ("+n+")";
            };
            exclude.Click+=delegate{ManageOutputs();updateCount();};
            updateCount();
            Action<bool> enable=delegate(bool on){
                o.edgeEnabled=on;
                layout.Enabled=wifi.Enabled=volume.Enabled=bluetooth.Enabled=exclude.Enabled=hint.Enabled=on;
            };
            Switch(main,"显示边缘状态栏",null,
                o.edgeEnabled,"EdgeEnabled",enable);
            Switch(wifi,"Wi-Fi","绿点表示已连接，红点表示近期连接失败，灰点表示未连接。",
                o.edgeWifi,"EdgeWifi",v=>o.edgeWifi=v);
            Switch(volume,"音量","滚轮调节音量并显示面板，每格 2%。点击喇叭静音，点击色点切换设备。",
                o.edgeVolume,"EdgeVolume",v=>o.edgeVolume=v);
            Switch(bluetooth,"蓝牙音频","悬停色点查看设备名称，点击连接并切换输出。白环表示当前输出。",
                o.edgeBluetooth,"EdgeBluetooth",v=>o.edgeBluetooth=v);
            enable(o.edgeEnabled);
        }
    }
}
