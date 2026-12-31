using System.Globalization;
using AStudio;

// Project only from the existing, verified readback. Never re-open a source
// chart or expose the editor's event objects to the navigation layer.
namespace ShortLab.Core.Editing
{
    internal sealed partial class LegacyImage
    {
        internal ImmutableArray<InspectionEvent> InspectionEvents(){
            var result=ImmutableArray.CreateBuilder<InspectionEvent>();
            if(b!=null){
                foreach(var e in b.Events){
                    var v=e.Values;
                    bool til=e.Tag=="til ";
                    var tick=v[til?1:0].Integer??throw new InvalidDataException("事件缺少时刻");
                    string value=e.Tag=="beat"
                        ? FormattableString.Invariant($"{v[1].Integer}/{v[2].Integer}")
                        : (v[^1].Real??throw new InvalidDataException("事件缺少数值")).ToString("R",CultureInfo.InvariantCulture);
                    result.Add(new(result.Count,e.Tag,tick,til?v[0].Integer:null,value,$"evnt #{result.Count} @0x{e.Offset:X}"));
                }
            }else{
                // Text timing rows belong to the header, not to binary evnt.
                foreach(var row in t!.Rows){
                    if(row.Timing is not {} ev)continue;
                    string value=ev.Value?.Token??FormattableString.Invariant($"{ev.Numerator}/{ev.Denominator}");
                    result.Add(new(result.Count,ev.Kind,ev.Position,ev.Axis,value,$"行 {row.Number} · HEADER @0x{row.ByteOffset:X}"));
                }
            }
            return result.ToImmutable();
        }
    }
    internal sealed partial class ShortSession
    {
        internal ImmutableArray<InspectionEvent> InspectionEvents(){
            lock(gate)return readback.InspectionEvents();
        }
    }
}
internal sealed partial class ReviewedSession
{
    internal ImmutableArray<InspectionEvent> InspectionEvents(){
        lock(gate)return current.InspectionEvents();
    }
}
namespace AStudio
{
    internal sealed partial class Document
    {
        internal ImmutableArray<InspectionEvent> LinkedEvents(RevisionKey key){
            lock(gate){
                Expect(key);
                return session.InspectionEvents();
            }
        }
    }
}
