using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

internal sealed partial class Overview {
    sealed partial class EdgeBar {
        internal List<EdgeDevices.Output> bluetooth;
        internal string connecting,bluetoothError;
        CancellationTokenSource request;
        int scan;
        void CancelBluetooth(){
            ++scan;
            if(request!=null){request.Cancel();request=null;}
            connecting=null;
        }
        internal async void ReadBluetooth(){
            if(disposed||popup==null||popup.item!=2||request!=null)return;
            int ticket=++scan;
            try{
                var list=await Task.Run(()=>EdgeDevices.Outputs(true));
                if(ticket!=scan)return;
                bluetooth=host.excludedOutputs.Visible(list);
                bluetoothHidden=list.Count>0&&bluetooth.Count==0;
                Audio();
            }catch(Exception){
                if(ticket!=scan)return;
                bluetoothError="无法读取设备，请检查蓝牙设置";
            }
            Update();
        }
        internal async void ChooseBluetooth(EdgeDevices.Output device){
            if(disposed||request!=null||popup==null||popup.item!=2)return;
            ++scan;
            var operation=request=new CancellationTokenSource();
            connecting=device.id;bluetoothError=null;
            Update();
            try{
                var token=operation.Token;
                var connect=Task.Run(()=>EdgeDevices.ConnectBluetooth(device,token),token);
                // A driver can block while the headset is out of range. Never wait on the UI thread.
                var done=await Task.WhenAny(connect,Task.Delay(12000,token));
                if(request!=operation||disposed)return;
                if(done!=connect||!await connect){
                    bluetoothError="未能连接，请确认设备已开机";
                    return;
                }
                var current=await Task.Run(()=>{
                    token.ThrowIfCancellationRequested();
                    EdgeDevices.SelectOutput(device.id);
                    return EdgeDevices.Volume(-1,0,false);
                },token);
                if(request!=operation||disposed)return;
                sound=current;
                if(current.id!=device.id)bluetoothError="已连接，切换输出失败";
            }catch(Exception){
                if(request==operation)bluetoothError="连接或切换失败，请检查蓝牙设置";
            }finally{
                operation.Cancel();operation.Dispose();
                if(request==operation){
                    request=null;connecting=null;
                    Update();ReadBluetooth();
                }
            }
        }
    }
    sealed partial class EdgePopup {
        void DrawBluetooth(Graphics g){
            Line(g,"蓝牙音频",5,ForeColor);
            string status=bar.bluetoothError;
            if(status==null){
                if(bar.connecting!=null)status="正在连接并切换输出…";
                else if(Devices==null)status="正在读取设备…";
                else if(Count==0)status=bar.bluetoothHidden?"已排除全部蓝牙音频设备":"没有蓝牙音频设备，点齿轮配对";
                else if(hot>=0&&hot<Count)status=Devices[hot].name;
                else if(active>=0)status=Devices[active].name;
                else status="点击色点连接并切换输出";
            }
            Line(g,status,40,bar.bluetoothError!=null?Color.Salmon:Color.Gainsboro);
        }
    }
}