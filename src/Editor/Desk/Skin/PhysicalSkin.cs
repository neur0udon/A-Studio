using AStudio;
using System.Runtime.CompilerServices;

// Projection follows the same locked readback path as Inspection/Events.cs.
// It stores only fixed texture names, arrow directions and palette flags. No chart bytes, model
// references, or commands escape the session.
namespace ShortLab.Core.Editing
{
    internal sealed partial class LegacyImage
    {
        internal PhysicalSkin SkinFaces(Frame frame){
            if(Count!=frame.Items.Length)return PhysicalSkin.Empty;
            string?[]? faces=null;
            HashSet<int>? inverted=null;
            int i=0;
            bool Add(long tick,int x,int width,string? face){
                if(i>=frame.Items.Length)return false;
                var row=frame.Items[i];
                if(row.Index!=i||row.Tick!=tick||row.X!=x||row.Width!=width)return false;
                if(face!=null&&row.Reference==null)(faces??=new string?[Count])[i]=face;
                i++;
                return true;
            }
            if(b!=null){
                if(b.Marker!=4)return PhysicalSkin.Empty;
                foreach(var n in b.Notes){
                    // Same phase convention as Chart.Physical. A control point
                    // is geometry only. Never guess the role from time or X.
                    string role=n.Phase switch{1=>"BG",2=>"ST",3=>"LC",4=>"CC",5=>"EN",_=>"N"};
                    string? face=NoteSkin.Chain((M11.Kind)n.Kind,role);
                    // Keep legacy direction 0 for R7. Margrete 2.4 also stores
                    // six distinct directions, even on arrows without a TAP.
                    if(n.Kind==7&&n.Phase==0&&n.Modifier is 0 or 1&&n.Variation==0&&n.Byte5==0&&
                       n.HeightWord==80&&n.Axis==0&&n.Extra==null){
                        face=n.Direction==0?"arrow-UC":MargreteAirCode.FromBinary(n.Direction);
                        if(face!=null&&n.Modifier==1)(inverted??=[]).Add(i);
                    }
                    if(!Add(n.Tick,n.Byte7,n.Width,face))return PhysicalSkin.Empty;
                }
            }else if(t!=null){
                foreach(var r in t.Rows){
                    if(r.Note is not {} n)continue;
                    var kind=n.Kind switch{
                        "h"=>M11.Kind.Hold,"s"=>M11.Kind.Slide,"S"=>M11.Kind.AirSlide,_=>M11.Kind.Unknown
                    };
                    var face=n.Kind=="a"?MargreteAirCode.FromText(n.Direction):NoteSkin.Chain(kind,n.LongAttr);
                    if(!Add(n.Tick,n.X,n.Width,face))return PhysicalSkin.Empty;
                }
            }
            return i==Count&&faces!=null?new PhysicalSkin(faces,inverted):PhysicalSkin.Empty;
        }
    }

    internal sealed partial class ShortSession
    {
        internal PhysicalSkin SkinFaces(Frame state){
            lock(gate)return Current==state.Key?readback.SkinFaces(state):PhysicalSkin.Empty;
        }
    }
}

internal sealed partial class ReviewedSession
{
    internal PhysicalSkin SkinFaces(Frame state){
        lock(gate)return current.SkinFaces(state);
    }
}

namespace AStudio
{
    internal sealed partial class Document
    {
        internal PhysicalSkin SkinFaces(Frame state){
            lock(gate)return ReferenceEquals(frame,state)?session.SkinFaces(state):PhysicalSkin.Empty;
        }
    }

    internal sealed partial class Controller
    {
        internal PhysicalSkin SkinFaces(Frame state)=>PhysicalSkin.For(doc,state);
    }

    internal sealed class PhysicalSkin(string?[] faces,HashSet<int>? inverted=null)
    {
        internal static readonly PhysicalSkin Empty=new([]);
        static readonly ConditionalWeakTable<Frame,PhysicalSkin> cache=new();
        string? Code(int index)=>(uint)index<(uint)faces.Length?faces[index]:null;
        bool HasInversion(int index)=>inverted?.Contains(index)==true;
        internal static bool Inverted(Frame state,int index)=>
            cache.TryGetValue(state,out var saved)&&saved.HasInversion(index);
        // The flat renderer still expects the texture family; the perspective
        // renderer needs the exact direction, including left and right.
        internal string? this[int index]=>Code(index) switch{
            "arrow-UL" or "arrow-UC" or "arrow-UR"=>"airup",
            "arrow-DL" or "arrow-DC" or "arrow-DR"=>"airdw",
            var other=>other
        };

        internal static PhysicalSkin For(Document doc,Frame state){
            if(cache.TryGetValue(state,out var saved))return saved;
            if(!ReferenceEquals(doc.View,state))return Empty;
            return cache.GetValue(state,doc.SkinFaces);
        }

        internal static string Direction(Frame state,int index,string raw){
            if(raw!="Kind7"||!cache.TryGetValue(state,out var saved))return raw;
            return saved.Code(index) switch{
                "arrow-UC"=>"aUC","arrow-UL"=>"aUL","arrow-UR"=>"aUR",
                "arrow-DC"=>"aDC","arrow-DL"=>"aDL","arrow-DR"=>"aDR",_=>raw
            };
        }
    }
}
