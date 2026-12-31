using Chuni.Core.Binary;
using Chuni.Core.Text;

namespace ShortLab.Core.Editing;

// Diagnostic only. Policy and the physical slot decide whether a reference exists.
// Read stored values, never an inferred height or an interpreted unknown bit.
internal static class ProtectionDetails
{
    internal static string? Binary(RawNote n, bool knownDirection)
    {
        if(n.Kind is <2 or >4)return "超出 A 批短键范围";
        if(n.Phase!=0||n.Extra!=null)return "附属或扩展记录";
        if(knownDirection&&n.Modifier==0&&n.Variation==0&&n.Byte5==0&&n.HeightWord==80&&n.Axis==0)return null;
        var causes=new List<string>(3);
        void Field(int offset,string label,uint value)=>
            causes.Add(FormattableString.Invariant($"{label} {value}（+{offset}）"));
        if(!knownDirection)Field(2,"未知方向码",n.Direction);
        if(n.Modifier!=0)Field(3,"修饰字节",n.Modifier);
        if(n.Variation!=0)Field(4,"变体字节",n.Variation);
        if(n.Byte5!=0)Field(5,"未知字节",n.Byte5);
        if(n.HeightWord!=80)Field(8,"高度原值",n.HeightWord);
        if(n.Axis!=0)Field(16,"轴原值",n.Axis);
        return string.Join("，",causes)+"。原记录保留";
    }

    // Only bounded, known-safe tokens can appear in UI text. Noncanonical
    // zeroes also block Policy.Text, even if the numeric parser reads 0.
    static string Describe(string value)
    {
        if(value.Length is <1 or >24)return "非常规写法";
        foreach(char c in value)
            if(!char.IsAsciiLetterOrDigit(c)&&c is not ('.' or '-' or '+'))return "非常规写法";
        return value;
    }

    internal static string? Text(Note n,IReadOnlyList<string> fields,bool knownDirection)
    {
        if(n.Kind is not ("e" or "f" or "d"))return "超出 A 批短键范围";
        if(n.Depth!=0||n.ParentLine!=null)return "附属记录";
        if(fields.Count is not (10 or 11))return "短键列数未经确认";
        if(knownDirection&&fields[1]=="N"&&fields[3]=="N"&&fields[7]=="8"&&fields[8]=="0"&&fields[9]=="0"&&
           (fields.Count==10||fields[10]=="0"))return null;
        var causes=new List<string>(3);
        void Field(int column,string name,string standard)
        {
            string token=fields[column-1];
            if(token!=standard)causes.Add(FormattableString.Invariant($"{name}第 {column} 列为 {Describe(token)}"));
        }
        Field(2,"长键属性","N");
        if(!knownDirection)causes.Add(n.Direction=="OI"?"旧方向 OI 只读（第 3 列）":
            "未知方向（第 3 列）"+Describe(fields[2]));
        Field(4,"附加属性","N");
        Field(8,"高度","8");
        Field(9,"轴","0");
        Field(10,"变体","0");
        if(fields.Count==11)Field(11,"尾值","0");
        return string.Join("，",causes)+"，原行保留";
    }
}
