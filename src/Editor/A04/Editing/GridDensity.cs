using System.Globalization;

namespace AStudio;

internal static class GridDensity
{
    // A whole note has 1920 integer ticks. For any signature, a finer
    // subdivision has no additional addressable position. Preserve the
    // typed digits separately and never allocate a grid per input unit.
    internal const int EveryTick=1921;
    internal static bool TryNumber(string? input,out string digits,out int effective){
        digits="";effective=0;
        if(string.IsNullOrEmpty(input))return false;
        int start=0;
        while(start<input.Length&&input[start]=='0')start++;
        if(start==input.Length)return false;
        for(int i=start;i<input.Length;i++){
            if(input[i] is <'0' or >'9')return false;
            if(effective<EveryTick)effective=Math.Min(EveryTick,effective*10+(input[i]-'0'));
        }
        digits=input[start..];return true;
    }
    internal static bool HasValidDigits(int units,string? digits)=>
        digits==null||units==EveryTick&&TryNumber(digits,out var normalized,out var value)&&
        value==units&&normalized==digits;

    internal static bool Fine(int bottom,int units)=>(long)bottom*units>1920;
    internal static long Snap(M11.Timing time,double raw,int units)=>MeterOrigins.For(time).Nearest(raw,units);
    internal static string Display(int value)=>value switch{
        0=>"自由",EveryTick=>"逐 tick",_=>$"每拍 {value} 格"
    };
}

internal sealed partial class DeskPrefs
{
    string? sessionDigits;
    internal string CurrentDensity=>Divisions==GridDensity.EveryTick?
        sessionDigits??loaded?.Settings.Density??Divisions.ToString(CultureInfo.InvariantCulture):
        Divisions==0?"":Divisions.ToString(CultureInfo.InvariantCulture);
    // The regular settings envelope has a byte limit. An extremely long input
    // still works for this session. If it cannot fit, save the exact effective
    // tick policy, report the distinction and retain the digits in memory.
    internal bool SaveNumbers(InputRouter router,int width,int divisions,string digits){
        lock(gate){
            var (_,state)=Current(router);
            if(!GridDensity.TryNumber(digits,out var canonical,out int count)||count!=divisions||canonical!=digits)
                throw new InvalidDataException("节拍密度需要正整数。");
            var settings=Preferences.Capture(router,Brush,width,divisions);
            bool tooLarge=false;
            if(divisions==GridDensity.EveryTick){
                var full=settings with{Density=digits,SkyX108=state.Settings.SkyX108,SkyZ108=state.Settings.SkyZ108};
                tooLarge=digits.Length>131072||
                    Preferences.DeskEncode(full with{Keys=[..full.Keys,..state.Inactive]}).Length>131072;
                if(!tooLarge)settings=full;
            }
            Publish(router,settings,false);
            sessionDigits=tooLarge?digits:null;
            router.Configure(Brush,width,divisions);
            return !tooLarge;
        }
    }
}
