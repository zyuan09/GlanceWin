using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

internal static class StartupSafety {
    static bool Trusted(SecurityIdentifier sid){
        return sid.IsWellKnown(WellKnownSidType.LocalSystemSid)||
               sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)||
               sid.Value=="S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
    }
    // Conservative allow-list. A deny rule is not used to waive an unsafe grant.
    internal static bool Protected(FileSystemSecurity acl,bool ancestor,bool root){
        if(!Trusted((SecurityIdentifier)acl.GetOwner(typeof(SecurityIdentifier))))return false;
        if((new RawSecurityDescriptor(acl.GetSecurityDescriptorBinaryForm(),0)).DiscretionaryAcl==null)return false;
        FileSystemRights unsafeRights=FileSystemRights.ChangePermissions|FileSystemRights.TakeOwnership|
            FileSystemRights.DeleteSubdirectoriesAndFiles;
        if(!root)unsafeRights|=FileSystemRights.Delete;
        if(!ancestor)unsafeRights|=FileSystemRights.Write;
        foreach(FileSystemAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))){
            if(rule.AccessControlType!=AccessControlType.Allow||
               (rule.PropagationFlags&PropagationFlags.InheritOnly)!=0)continue;
            if((rule.FileSystemRights&unsafeRights)!=0&&!Trusted((SecurityIdentifier)rule.IdentityReference))return false;
        }
        return true;
    }
    internal static string Problem(string path){
        try{
            var file=new FileInfo(path);
            if(!file.Exists||path.IndexOf('%')>=0||path.StartsWith(@"\\")||
               new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)return "请使用本地固定磁盘上的程序。";
            if((file.Attributes&FileAttributes.ReparsePoint)!=0||!Protected(file.GetAccessControl(),false,false))
                return "程序文件未受保护。";
            bool ancestor=false;
            for(DirectoryInfo dir=file.Directory;dir!=null;dir=dir.Parent){
                if((dir.Attributes&FileAttributes.ReparsePoint)!=0||
                   !Protected(dir.GetAccessControl(),ancestor,dir.Parent==null))
                    return "无法确认目录受保护："+dir.FullName;
                ancestor=true;
            }
            return null;
        }catch(Exception ex){return "无法核验启动路径："+ex.Message;}
    }
}
