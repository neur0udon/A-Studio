namespace AStudio;

internal sealed partial class Document
{
    // Browse requires an actual note. A canonical, new r0 may bypass Browse
    // only while it equals the entire original image, including its identity.
    void CheckBlank(byte[] bytes,Frame state){
        static void Need(bool ok){
            if(!ok)throw new InvalidDataException("空白稿身份、时间轴或物理记录与起点不符");
        }
        if(state.Layout=="B"&&!canonicalStart81){
            var empty=ReadEmpty81(bytes);
            Need(family=="MGXC/4"&&state.Key.Hash==LabFiles.Digest(bytes)&&state.Items.IsEmpty&&
                 state.ShortRows==0&&state.AppendBlock==null&&song==empty.Song&&difficulty==empty.Difficulty&&
                 clock.Tempos.SequenceEqual(empty.Time.Tempos)&&clock.Measures.SequenceEqual(empty.Time.Measures));
            return;
        }
        Need(BlankSeed.TryRead(bytes,out var layout,out var id)&&state.Layout==layout&&
             state.Key.Hash==SourceHash&&SourceHash==LabFiles.Digest(bytes)&&
             song==BlankSeed.SongId(layout,id)&&difficulty==BlankSeed.Difficulty&&
             state.Items.IsEmpty&&state.ShortRows==0&&state.AppendBlock==null);
        if(layout=="B"){
            var b=Chuni.Core.Binary.MgxcLayout.Inspect(bytes);
            b.ValidateBindings();
            Need(family=="MGXC/4"&&b.Marker==4&&b.MatchesRebuild(bytes)&&b.Notes.Count==0&&b.Masks.Count==0&&
                 b.Chunks.Select(c=>c.Tag).SequenceEqual(new[]{"meta","evnt","dat2"})&&
                 b.Chunks[^1].Length==0&&b.Events.Count==2&&
                 b.Events.Single(e=>e.Tag=="beat").Values.Select(v=>v.Integer).SequenceEqual(new long?[]{0,4,4})&&
                 b.Events.Single(e=>e.Tag=="bpm ").Values[0].Integer==0&&
                 b.Events.Single(e=>e.Tag=="bpm ").Values[1].Real==120&&
                 System.Text.Encoding.ASCII.GetString(b.Metadata.Single(e=>e.Tag=="sgid").Field.Extra.Span)==song);
        }else{
            var t=Chuni.Core.Text.MgcfDocument.Parse(bytes);
            var lines=t.Rows.Select(r=>string.Join('\t',r.Fields)).ToArray();
            Need(family=="MGCF0/V2"&&!t.HasBom&&t.Rebuild().AsSpan().SequenceEqual(bytes)&&
                 t.Rows.All(r=>r.Note==null&&r.Ending=="\n")&&lines.Contains("SONGID\t"+song)&&
                 lines.Contains("DIFFICULTY\t3")&&lines.Contains("MAINBPM\t120")&&
                 lines[^3]=="BPM\t0\t120"&&lines[^2]=="BEAT\t0\t4\t4"&&lines[^1]=="BEGIN\tNOTES");
        }
    }
}
