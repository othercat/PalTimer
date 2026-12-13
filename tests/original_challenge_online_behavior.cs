using Pal98Timer;
using System;
using System.Linq;
using System.Threading.Tasks;

internal static partial class CompetitionBehavior
{
    static async Task OriginalChallengeOnlineCases()
    {
        var store=Store("original-challenge-capability");var wire=new Fake();var auth=new FakeAuth();
        var client=new CompetitionClient(store,wire,auth);client.Configure(Config());
        await Until(()=>wire.Registers>0,"challenge compatibility server registered");
        var identity=new OriginalChallengeIdentity {Id=Guid.NewGuid().ToString(),Revision=1,
            Content="paldll-dx9-pal98fix-classic-v5",RulesHash=new string('c',64),Title="挑战",
            EffectiveIni="[Challenge]\nSchemaVersion=1\nOriginalFastFade=1\nPriorityOriginalFastFade=0\n"};
        var start=Observation("challenge",0);start.Ranking=identity.Decorate(start.Ranking);client.Publish(start);
        var finish=Observation("challenge",2);finish.Ranking=identity.Decorate(finish.Ranking);client.Publish(finish);
        await Until(()=>store.LoadPending(Config()).Any(p=>p.LastStatus?.Contains("原版挑战") == true),"unsupported server retains challenge score for upgrade");
        var pending=store.LoadPending(Config()).Single();string payload=pending.Payload;
        Check(wire.Posts==0 && payload.Contains("challenge.id"),"old server receives no downgraded challenge score");
        int seals=auth.Seals;wire.Features=new[]{CompetitionProtocol.RestartTimeFeature,"original-challenge-ranking.v1"};client.Retry();
        await Until(()=>wire.Posts==1,"upgraded server receives the retained challenge score");
        Check(wire.Payloads.Single()==payload && auth.Seals==seals,"upgrade preserves exact signed facts without resealing");
        await client.CloseAsync();

        // Exercise OnlineV2 with both a locked challenge and the current
        // nostalgia producer. A same-process P changes only restart time.
        store=Store("original-challenge-in-process-p");
        wire=new Fake {V2=true, Features=new[]{CompetitionProtocol.RestartTimeFeature,"original-challenge-ranking.v1"}};
        client=new CompetitionClient(store,wire,new FakeAuth());client.Configure(Config());
        await Until(()=>wire.Registers>0,"same-process P offline client ready");
        identity.Nostalgia=true;
        foreach(var step in new[]{0,1,1,2}) {
            var sample=AutoObservation("return-title",step,true);
            sample.Hardcore.rules_version=5;
            sample.Ranking=identity.Decorate(sample.Ranking);
            sample.RestartMilliseconds=step==0?0:step==1?1280:3460;
            client.Publish(sample);
        }
        await Until(()=>wire.Posts==1,"one result across same-process P");
        var run=CompetitionProtocol.Json().Deserialize<CompetitionRun>(wire.Payloads.Single());
        Check(run.protocol==CompetitionProtocol.OnlineV2 && run.restart_ms==3460 &&
            run.hardcore.run_verified && run.hardcore.rules_version==5 &&
            run.observations.initial_hardcore.rules_version==5 && run.observations.initial_hardcore.run_verified &&
            run.ranking.rules["challenge.id"]==identity.Id && run.ranking.configuration_id==run.observations.initial_ranking.configuration_id &&
            run.ranking.rules["config.slot.OriginalFastFade"]=="1" && run.ranking.rules["config.slot.PriorityOriginalFastFade"]=="0" &&
            !run.observations.issues.Any() && CompetitionProtocol.Validate(run)=="",
            "same-process P keeps challenge, v5 evidence, actual settings, splits and restart milliseconds");
        await client.CloseAsync();
    }
}
