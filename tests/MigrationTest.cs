using System;
using Microsoft.Win32;
class MigrationTest {
    public static void Main(){
        string name=@"Software\GlanceTest-"+Guid.NewGuid().ToString("N");
        using(var temp=Registry.CurrentUser.CreateSubKey(name)){
            using(var old=temp.CreateSubKey("old"))
            using(var current=temp.CreateSubKey("new")){
                old.SetValue("Frost26",52);old.SetValue("Delay22",7);
                old.SetValue("Unknown",15);old.SetValue("Exit25","bad");
                current.SetValue("Delay22",44);
                Preferences.CopyMissing(old,current);
                Preferences.CopyMissing(old,current);
                if(!Equals(52,current.GetValue("Frost26"))||!Equals(44,current.GetValue("Delay22"))||
                   current.GetValue("Unknown")!=null||current.GetValue("Exit25")!=null||
                   !Equals(7,old.GetValue("Delay22")))throw new Exception("migration");
            }
        }
        Registry.CurrentUser.DeleteSubKeyTree(name);
        Console.WriteLine("Settings migration passed");
    }
}
