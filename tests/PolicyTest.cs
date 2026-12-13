using System;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows.Forms;
class PolicyTest {
    static void Check(bool ok){if(!ok)throw new Exception("Policy regression");}
    static FileSecurity Sample(WellKnownSidType who,FileSystemRights rights){
        var acl=new FileSecurity();
        acl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null));
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(who,null),rights,AccessControlType.Allow));
        return acl;
    }
    static void Reject(string raw){
        try{StartupService.ParseStandard(raw);}
        catch(InvalidOperationException){return;}
        throw new Exception("Unowned entry accepted");
    }
    static void Main(){
        string exe=@"C:\Example Test\Glance.exe";
        Check(StartupService.ParseStandard(StartupService.StandardCommand(exe))==exe);
        Check(StartupService.ParseStandard(null)==null);
        Reject("unrelated.exe");Reject("\"x.exe\" --background --standard");
        Reject(StartupService.StandardCommand(exe)+" --other");
        Check(StartupService.Label(null,null,false).EndsWith("普通"));
        Check(StartupService.Label(null,null,true).EndsWith("增强"));
        Check(StartupService.Label(exe,null,false).Contains("需增强模式"));
        Check(StartupService.Label(exe,exe,true).Contains("重复"));
        Check(StartupService.Label(null,Application.ExecutablePath,true).StartsWith("关闭"));
        Check(!RunMode.Accept(new[]{"exe","--switch","wrong","admin",Guid.NewGuid().ToString("N")}));
        Check(!RunMode.Accept(new[]{"exe","--switch",RunMode.Sid,"standard","invalid"}));
        Check(StartupSafety.Protected(Sample(WellKnownSidType.BuiltinUsersSid,FileSystemRights.ReadAndExecute),false,false));
        Check(StartupSafety.Protected(Sample(WellKnownSidType.LocalSystemSid,FileSystemRights.FullControl),false,false));
        Check(!StartupSafety.Protected(Sample(WellKnownSidType.AuthenticatedUserSid,FileSystemRights.Modify),false,false));
        Check(!StartupSafety.Protected(Sample(WellKnownSidType.WorldSid,FileSystemRights.DeleteSubdirectoriesAndFiles),true,false));
        Check(!StartupSafety.Protected(Sample(WellKnownSidType.BuiltinUsersSid,FileSystemRights.ChangePermissions),true,false));
        Check(!StartupSafety.Protected(Sample(WellKnownSidType.WorldSid,FileSystemRights.WriteData),false,false));
        Console.WriteLine("Command parsing, user identity, startup modes and ACL tests passed");
    }
}
