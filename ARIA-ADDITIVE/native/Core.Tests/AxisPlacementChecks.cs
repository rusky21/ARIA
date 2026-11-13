using Aria.Additive.Contracts;
using Aria.Additive.Core;

internal static class AxisPlacementChecks
{
    private sealed class Clock : TimeProvider { public DateTimeOffset Now=DateTimeOffset.Parse("2026-10-24T12:00:00Z"); public override DateTimeOffset GetUtcNow()=>Now; }
    private static void Check(bool value) { if(!value) throw new InvalidOperationException("Placement assertion failed."); }
    private static void Reject(Action action) { try { action(); } catch(PolicyException) { return; } throw new InvalidOperationException("Expected rejection."); }
    private static (EquipmentRegistry Registry,Guid Id) Equipment(Clock clock,double[] bed,string shape="rectangular",bool exclusions=true, EquipmentEvidenceKind evidence=EquipmentEvidenceKind.VerifiedAdapter)
    {
        var registry=new EquipmentRegistry(clock); var id=registry.Register();
        registry.Observe(id,new("fixture-model","fff","fixture-firmware",new(shape,bed,exclusions),["pla"],"pla",.4),new(evidence,"fixture",clock.Now),true);
        return(registry,id);
    }
    public static async Task RunAsync(Func<string,Func<Task>,Task> test)
    {
        await test("placement enumerates exactly 24 unique proper orthogonal rotations without mirrors",async()=>{
            var clock=new Clock(); var equipment=Equipment(clock,[200,200,200]); using var models=new SessionModels();
            var model=await models.ImportAsync("box.stl",Box(72,30,10));
            var report=new AxisPlacementPlanner(models,equipment.Registry,clock).Analyze(model.ModelId,equipment.Id,true,2);
            Check(report.Decision=="candidate-found" && report.ExaminedOrientations==24 && report.Candidates.Length==24 && !report.CanStartPrint);
            Check(report.Candidates.Select(c=>string.Join(',',c.RotationRowMajor)).Distinct().Count()==24);
            foreach(var candidate in report.Candidates) {
                var m=candidate.RotationRowMajor;
                Check(m.Length==9 && m.All(x=>x is -1 or 0 or 1));
                for(var i=0;i<3;i++) for(var j=0;j<3;j++) Check(Enumerable.Range(0,3).Sum(k=>m[i*3+k]*m[j*3+k])==(i==j?1:0));
                Check(m[0]*(m[4]*m[8]-m[5]*m[7])-m[1]*(m[3]*m[8]-m[5]*m[6])+m[2]*(m[3]*m[7]-m[4]*m[6])==1);
            }
        });
        await test("placement finds fit after axis permutation while original orientation does not fit",async()=>{
            var clock=new Clock(); var equipment=Equipment(clock,[35,75,15]); using var models=new SessionModels(); var model=await models.ImportAsync("box.stl",Box(72,30,10));
            var report=new AxisPlacementPlanner(models,equipment.Registry,clock).Analyze(model.ModelId,equipment.Id,true,1);
            Check(report.Decision=="candidate-found" && report.Candidates.Length==4 && report.Candidates.All(c=>c.DimensionsMm.SequenceEqual(new double[]{30,72,10})));
            Check(report.Candidates.All(c=>c.OrientationId!="axis-00"));
        });
        await test("placement translations keep every transformed corner inside clearance in normalized bed coordinates",async()=>{
            var clock=new Clock(); var bed=new double[]{100,110,120}; var equipment=Equipment(clock,bed); using var models=new SessionModels();
            var model=await models.ImportAsync("box.stl",Box(72,30,10));
            var report=new AxisPlacementPlanner(models,equipment.Registry,clock).Analyze(model.ModelId,equipment.Id,true,2);
            foreach(var c in report.Candidates) foreach(var x in new[]{0d,72}) foreach(var y in new[]{0d,30}) foreach(var z in new[]{0d,10}) {
                double[] p=[x,y,z];
                for(var row=0;row<3;row++) { var value=c.TranslationMm[row]+Enumerable.Range(0,3).Sum(k=>c.RotationRowMajor[row*3+k]*p[k]); Check(value>=2 && value<=bed[row]-2); }
            }
        });
        await test("placement distinguishes no tested axis fit from universal manufacturing impossibility",async()=>{
            var clock=new Clock(); var equipment=Equipment(clock,[9,9,9]); using var models=new SessionModels(); var model=await models.ImportAsync("box.stl",Box(72,30,10));
            var report=new AxisPlacementPlanner(models,equipment.Registry,clock).Analyze(model.ModelId,equipment.Id,true,0);
            Check(report.Decision=="no-axis-aligned-fit" && report.ExaminedOrientations==24 && report.Candidates.Length==0 && report.Scope=="axis-aligned-24-normalized-bounds");
            Check(report.Reasons.Contains("PROCESS_AND_COLLISIONS_NOT_QUALIFIED") && !report.CanStartPrint);
        });
        await test("placement unit confirmation gates dimensional conclusions",async()=>{
            var clock=new Clock(); var equipment=Equipment(clock,[9,9,9]); using var models=new SessionModels(); var model=await models.ImportAsync("box.stl",Box(72,30,10));
            var report=new AxisPlacementPlanner(models,equipment.Registry,clock).Analyze(model.ModelId,equipment.Id,false,0);
            Check(report.Decision=="insufficient-data" && report.ExaminedOrientations==0 && report.Reasons.Contains("UNITS_UNCONFIRMED"));
        });
        await test("placement refuses unknown exclusion zones unconfirmed identity and unsupported envelope",async()=>{
            var clock=new Clock(); using var models=new SessionModels(); var model=await models.ImportAsync("box.stl",Box(72,30,10));
            foreach(var equipment in new[] { Equipment(clock,[200,200,200],exclusions:false), Equipment(clock,[200,200,200],evidence:EquipmentEvidenceKind.DeviceReport), Equipment(clock,[200,200,200],shape:"cylindrical") }) {
                var report=new AxisPlacementPlanner(models,equipment.Registry,clock).Analyze(model.ModelId,equipment.Id,true,2);
                Check(report.Decision is "insufficient-data" or "unsupported" && report.Candidates.Length==0);
            }
        });
        await test("placement binds owned model hash and exact equipment generation and revision",async()=>{
            var clock=new Clock(); var equipment=Equipment(clock,[200,200,200]); using var models=new SessionModels(); var model=await models.ImportAsync("box.stl",Box(72,30,10));
            var planner=new AxisPlacementPlanner(models,equipment.Registry,clock); var first=planner.Analyze(model.ModelId,equipment.Id,true,2);
            Check(first.ModelId==model.ModelId && first.ModelSha256==model.Sha256 && first.InstanceId==equipment.Id && first.ObservationGeneration==1 && first.ConfigurationRevision==1);
            clock.Now=clock.Now.AddSeconds(1);
            equipment.Registry.Observe(equipment.Id,new("fixture-model","fff","fixture-firmware",new("rectangular",[200,200,200],true),["pla"],"pla",.6),new(EquipmentEvidenceKind.VerifiedAdapter,"fixture",clock.Now),true);
            var second=planner.Analyze(model.ModelId,equipment.Id,true,2);
            Check(second.ConfigurationRevision==2 && second.ObservationGeneration==2 && second.ConfigurationFingerprint!=first.ConfigurationFingerprint);
            Check(models.GetGeometry(model.ModelId).DimensionsMm.SequenceEqual(new double[]{72,30,10}));
            Check(models.GetGeometry(model.ModelId).Sha256==model.Sha256);
        });
        await test("placement rejects stale future snapshots foreign IDs and invalid clearance",async()=>{
            var clock=new Clock(); var equipment=Equipment(clock,[200,200,200]); using var models=new SessionModels(); var model=await models.ImportAsync("box.stl",Box(72,30,10));
            var planner=new AxisPlacementPlanner(models,equipment.Registry,clock);
            foreach(var clearance in new[]{double.NaN,double.PositiveInfinity,-1,20.01}) Reject(()=>planner.Analyze(model.ModelId,equipment.Id,true,clearance));
            Reject(()=>planner.Analyze(Guid.NewGuid(),equipment.Id,true,0)); Reject(()=>planner.Analyze(model.ModelId,Guid.NewGuid(),true,0));
            clock.Now=clock.Now.AddMinutes(3); Check(planner.Analyze(model.ModelId,equipment.Id,true,0).Decision=="insufficient-data");
            clock.Now=clock.Now.AddMinutes(-4); Check(planner.Analyze(model.ModelId,equipment.Id,true,0).Decision=="insufficient-data");
        });
        await test("placement is deterministic and clearance boundary is inclusive",async()=>{
            var clock=new Clock(); var equipment=Equipment(clock,[76,34,14]); using var models=new SessionModels(); var model=await models.ImportAsync("box.stl",Box(72,30,10));
            var planner=new AxisPlacementPlanner(models,equipment.Registry,clock); var a=planner.Analyze(model.ModelId,equipment.Id,true,2); var b=planner.Analyze(model.ModelId,equipment.Id,true,2);
            Check(a.Candidates.Any(c=>c.OrientationId=="axis-00"));
            Check(System.Text.Json.JsonSerializer.Serialize(a)==System.Text.Json.JsonSerializer.Serialize(b));
            Check(planner.Analyze(model.ModelId,equipment.Id,true,2.001).Candidates.Length==0);
        });
        await test("placement cancellation does not create or mutate a transformed model",async()=>{
            var clock=new Clock(); var equipment=Equipment(clock,[200,200,200]); using var models=new SessionModels(); var content=Box(72,30,10); var model=await models.ImportAsync("box.stl",content);
            using var cancellation=new CancellationTokenSource(); cancellation.Cancel();
            try { new AxisPlacementPlanner(models,equipment.Registry,clock).Analyze(model.ModelId,equipment.Id,true,2,cancellation.Token); throw new InvalidOperationException("Expected cancellation"); }
            catch(OperationCanceledException) { } Check(models.CopyContent(model.ModelId).SequenceEqual(content));
        });
    }
    private static byte[] Box(float x,float y,float z)
    {
        float[][] points=[[0,0,0],[x,0,0],[x,y,0],[0,y,0],[0,0,z],[x,0,z],[x,y,z],[0,y,z]];
        int[][] faces=[[0,2,1],[0,3,2],[4,5,6],[4,6,7],[0,1,5],[0,5,4],[1,2,6],[1,6,5],[2,3,7],[2,7,6],[3,0,4],[3,4,7]];
        using var stream=new MemoryStream(); using var writer=new BinaryWriter(stream);
        writer.Write(new byte[80]); writer.Write((uint)faces.Length);
        foreach(var face in faces) { writer.Write(0f);writer.Write(0f);writer.Write(0f);foreach(var index in face) foreach(var coordinate in points[index]) writer.Write(coordinate);writer.Write((ushort)0); }
        return stream.ToArray();
    }
}
