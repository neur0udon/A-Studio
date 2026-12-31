namespace AStudio;

// Read the entire script before creating a project. This pass is intentionally
// independent of document contents: Controller still resolves every physical
// index, tick collision, protected object and clipboard against the live frame.
internal static partial class CommandSchema
{
    const long LastTick=1_000_000_000;

    internal static void Validate(JsonElement graph){
        if(graph.ValueKind!=JsonValueKind.Object || graph.EnumerateObject().Count()!=2 ||
           !graph.TryGetProperty("layout",out var layout) || layout.ValueKind!=JsonValueKind.String ||
           !(layout.ValueEquals("B")||layout.ValueEquals("T")||layout.ValueEquals("G")) ||
           !graph.TryGetProperty("actions",out var actions) || actions.ValueKind!=JsonValueKind.Array ||
           actions.GetArrayLength() is <1 or >256)
            throw new InvalidDataException("脚本只接受 layout B/T/G 和 1 至 256 条 actions");
        if(System.Text.Encoding.UTF8.GetByteCount(graph.GetRawText())>65536)
            throw new InvalidDataException("动作文件超出 64 KiB 上限");

        bool preview=false;
        int step=0;
        foreach(var row in actions.EnumerateArray()){
            step++;
            try{
                preview=CheckAction(row,preview);
            }catch(Exception e)when(e is InvalidDataException or InvalidOperationException){
                throw new InvalidDataException($"预检未通过，动作 #{step}，{e.Message}",e);
            }
        }
        if(preview)throw new InvalidDataException($"预检未通过，动作 #{step} 后仍有未提交或取消的预览");
    }

    static bool CheckAction(JsonElement row,bool preview){
        if(row.ValueKind!=JsonValueKind.Array||row.GetArrayLength()==0)
            throw new InvalidDataException("每条动作应为非空数组");
        string Text(int index)=>row[index].ValueKind==JsonValueKind.String
            ? row[index].GetString()! : throw new InvalidDataException($"第 {index+1} 项应为字符串");
        long Integer(int index,long min,long max){
            var token=row[index];
            if(token.ValueKind!=JsonValueKind.Number || !token.TryGetInt64(out long n) || n<min || n>max)
                throw new InvalidDataException($"第 {index+1} 项应为 {min} 至 {max} 之间的整数");
            return n;
        }
        void Direction(bool add){
            string name=Text(1);
            if(!Enum.TryParse<Variant>(name,false,out var kind)||!Enum.IsDefined(kind)||kind.ToString()!=name)
                throw new InvalidDataException("短键方向无效");
            if(kind==Variant.Flick)throw new InvalidDataException("禁止新增或改成 FLICK N");
            if(add && kind is Variant.FlickLeft or Variant.FlickRight)
                throw new InvalidDataException("请先新增 FlickAuto，再选中并改向");
        }

        string op=Text(0);
        if(preview && op is not ("preview" or "anchor" or "commit" or "cancel"))
            throw new InvalidDataException("请先提交或取消预览");
        switch((op,row.GetArrayLength())){
            case ("select" or "append",>1):
                for(int i=1;i<row.GetArrayLength();i++)Integer(i,0,int.MaxValue);
                break;
            case ("hit" or "paste",3):
                Integer(1,0,LastTick);
                Integer(2,0,15);
                break;
            case ("box",5):
                long start=Integer(1,0,LastTick);
                Integer(2,start+1,LastTick+1);
                long left=Integer(3,0,15);
                Integer(4,left+1,16);
                break;
            case ("add",5):
                Direction(true);
                Integer(2,0,LastTick);
                long x=Integer(3,0,15);
                Integer(4,1,16-x);
                break;
            case ("turn",2): Direction(false);break;
            case ("width",2): Integer(1,1,16);break;
            case ("move" or "preview",3):
                long dt=Integer(1,-LastTick,LastTick);
                long dx=Integer(2,-15,15);
                if(dt==0&&dx==0)throw new InvalidDataException("移动量不能全为零");
                return op=="preview";
            case ("anchor",4):
                if(row[1].ValueKind!=JsonValueKind.Number || !row[1].TryGetDouble(out double tick) ||
                   !double.IsFinite(tick) || tick<0 || tick>LastTick)
                    throw new InvalidDataException("锚点 tick 应为有限的谱面坐标");
                Integer(2,0,int.MaxValue);
                Integer(3,0,15);
                return true;
            case ("commit",1):
                if(!preview)throw new InvalidDataException("没有可提交的预览");
                break;
            case ("switch",2):
                if(Text(1) is not ("main" or "alternate"))
                    throw new InvalidDataException("难度只接受 main 或 alternate");
                break;
            case ("clear" or "copy" or "mirror" or "delete" or "undo" or "redo" or
                  "cancel" or "save" or "checkpoint" or "reload" or "export",1): break;
            default: throw new InvalidDataException("动作名或参数数量无效");
        }
        return false;
    }
}
