namespace AStudio;

internal sealed partial class DeskPrefs
{
    const string AutoSaveFile813="autosave-r813.json";
    static ReadOnlySpan<byte> EncodedAuto813(bool enabled)=>
        enabled?"{\"enabled\":true}"u8:"{\"enabled\":false}"u8;
    static bool ReadAuto813(FileStream file){
        if(file.Length is >0 and <=32){
            var b=Preferences.DeskRead(file);
            if(b.AsSpan().SequenceEqual(EncodedAuto813(true)))return true;
            if(b.AsSpan().SequenceEqual(EncodedAuto813(false)))return false;
        }
        throw new InvalidDataException("自动保存偏好无效，原文件已保留。");
    }
    internal bool LoadAutoSave813(){
        lock(gate){
            var name=Path.Combine(root,AutoSaveFile813);
            LabFiles.GuardFile(name);
            if(!File.Exists(name))return true;
            using var f=Preferences.DeskPin(name);
            return ReadAuto813(f);
        }
    }
    internal void SaveAutoSave813(bool enabled){
        lock(gate){
            if(ReadOnly)throw new IOException("设置为只读。");
            if(LoadAutoSave813()==enabled)return;
            var dest=Path.Combine(root,AutoSaveFile813);
            var tmp=Path.Combine(root,$"pending-autosave-{Guid.NewGuid():N}.json");
            LabFiles.GuardFile(tmp);
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                LabFiles.CheckHandle(f);
                f.Write(EncodedAuto813(enabled));
                f.Flush(true);
            }
            using(var staged=Preferences.DeskPin(tmp,true)){
                if(ReadAuto813(staged)!=enabled)throw new IOException("自动保存偏好写入校验失败。");
                LabFiles.CheckHandle(staged);
                LabFiles.GuardFile(dest);
                File.Move(tmp,dest,true);
            }
            using var check=Preferences.DeskPin(dest);
            if(ReadAuto813(check)!=enabled)throw new IOException("自动保存偏好回读失败。");
        }
    }
}
