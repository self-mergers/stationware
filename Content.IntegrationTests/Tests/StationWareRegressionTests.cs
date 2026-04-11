#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server._StationWare.Challenges;
using Content.Server._StationWare.Challenges.Modifiers.Components;
using Content.Server.Polymorph.Components;
using Content.Server.Polymorph.Systems;
using Content.Shared.Polymorph;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests;

[TestFixture]
public sealed class StationWareRegressionTests : GameTest
{
    private static readonly ResPath ChallengeMapPath = new("/Maps/ChallengeMaps/deathmatch.yml");
    private static readonly ProtoId<PolymorphPrototype> MonkeyPolymorph = "Monkey";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false
    };

    [Test]
    public async Task ChallengeEndOnlyRevertsPolymorphedParticipants()
    {
        var pair = Pair;
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        EntityUid regular = default;
        EntityUid original = default;
        EntityUid polymorphed = default;
        EntityUid challenge = default;

        await server.WaitPost(() =>
        {
            regular = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            original = SEntMan.SpawnEntity("MobHuman", map.GridCoords);

            var polymorphSystem = SEntMan.System<PolymorphSystem>();
            var proto = SProtoMan.Index(MonkeyPolymorph);
            polymorphed = polymorphSystem.PolymorphEntity(original, proto.Configuration)!.Value;

            challenge = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var challengeEnd = new ChallengeEndEvent(
                new List<EntityUid> { regular, polymorphed },
                new Dictionary<NetUserId, bool>(),
                challenge,
                new StationWareChallengeComponent());

            SEntMan.EventBus.RaiseLocalEvent(challenge, ref challengeEnd, true);
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.EntityExists(regular), Is.True);
                Assert.That(SEntMan.HasComponent<PolymorphedEntityComponent>(regular), Is.False);
                Assert.That(SEntMan.EntityExists(original), Is.True);
                Assert.That(SEntMan.EntityExists(polymorphed), Is.False);
                Assert.That(pair.ServerLogHandler.FailingLogs, Is.Empty);
            });
        });
    }

    [Test]
    public async Task LoadMapModifierLoadsMovesAndCleansUpChallengeMap()
    {
        var pair = Pair;
        var server = pair.Server;
        var testMap = await pair.CreateTestMap();

        EntityUid player = default;
        EntityUid challenge = default;
        MapId challengeMap = MapId.Nullspace;

        await server.WaitPost(() =>
        {
            SEntMan.SpawnEntity("SpawnPointLatejoin", testMap.GridCoords);
            player = SEntMan.SpawnEntity("MobHuman", testMap.GridCoords);

            challenge = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var loadMap = SEntMan.EnsureComponent<LoadMapModifierComponent>(challenge);
            loadMap.MapPath = ChallengeMapPath;

            var init = new ChallengeInitEvent(challenge, new StationWareChallengeComponent());
            SEntMan.EventBus.RaiseLocalEvent(challenge, ref init);

            Assert.That(loadMap.Map, Is.Not.Null);
            challengeMap = loadMap.Map!.Value;

            var start = new ChallengeStartEvent(new List<EntityUid> { player }, challenge, new StationWareChallengeComponent());
            SEntMan.EventBus.RaiseLocalEvent(challenge, ref start);
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.System<SharedMapSystem>().MapExists(challengeMap), Is.True);
                Assert.That(SEntMan.GetComponent<TransformComponent>(player).MapID, Is.EqualTo(challengeMap));
            });
        });

        await server.WaitPost(() =>
        {
            var end = new ChallengeEndEvent(
                new List<EntityUid> { player },
                new Dictionary<NetUserId, bool>(),
                challenge,
                new StationWareChallengeComponent());

            SEntMan.EventBus.RaiseLocalEvent(challenge, ref end);
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var loadMap = SEntMan.GetComponent<LoadMapModifierComponent>(challenge);

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.System<SharedMapSystem>().MapExists(challengeMap), Is.False);
                Assert.That(SEntMan.GetComponent<TransformComponent>(player).MapID, Is.EqualTo(testMap.MapId));
                Assert.That(loadMap.Map, Is.Null);
                Assert.That(pair.ServerLogHandler.FailingLogs, Is.Empty);
            });
        });
    }

    [Test]
    public async Task LoadMapModifierCanRunSequentially()
    {
        var pair = Pair;
        var server = pair.Server;
        var testMap = await pair.CreateTestMap();

        EntityUid player = default;
        EntityUid challenge = default;
        MapId firstMap = MapId.Nullspace;
        MapId secondMap = MapId.Nullspace;

        await server.WaitPost(() =>
        {
            SEntMan.SpawnEntity("SpawnPointLatejoin", testMap.GridCoords);
            player = SEntMan.SpawnEntity("MobHuman", testMap.GridCoords);

            challenge = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var loadMap = SEntMan.EnsureComponent<LoadMapModifierComponent>(challenge);
            loadMap.MapPath = ChallengeMapPath;
        });

        await RunLoadMapCycle(challenge, player, mapId => firstMap = mapId);
        await RunLoadMapCycle(challenge, player, mapId => secondMap = mapId);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(firstMap, Is.Not.EqualTo(MapId.Nullspace));
                Assert.That(secondMap, Is.Not.EqualTo(MapId.Nullspace));
                Assert.That(secondMap, Is.Not.EqualTo(firstMap));
                Assert.That(SEntMan.System<SharedMapSystem>().MapExists(firstMap), Is.False);
                Assert.That(SEntMan.System<SharedMapSystem>().MapExists(secondMap), Is.False);
                Assert.That(SEntMan.GetComponent<TransformComponent>(player).MapID, Is.EqualTo(testMap.MapId));
                Assert.That(SEntMan.GetComponent<LoadMapModifierComponent>(challenge).Map, Is.Null);
                Assert.That(pair.ServerLogHandler.FailingLogs, Is.Empty);
            });
        });
    }

    private async Task RunLoadMapCycle(EntityUid challenge, EntityUid player, Action<MapId> captureMap)
    {
        await Server.WaitPost(() =>
        {
            var loadMap = SEntMan.GetComponent<LoadMapModifierComponent>(challenge);

            var init = new ChallengeInitEvent(challenge, new StationWareChallengeComponent());
            SEntMan.EventBus.RaiseLocalEvent(challenge, ref init);

            Assert.That(loadMap.Map, Is.Not.Null);
            captureMap(loadMap.Map!.Value);

            var start = new ChallengeStartEvent(new List<EntityUid> { player }, challenge, new StationWareChallengeComponent());
            SEntMan.EventBus.RaiseLocalEvent(challenge, ref start);
        });

        await Server.WaitRunTicks(1);

        await Server.WaitPost(() =>
        {
            var end = new ChallengeEndEvent(
                new List<EntityUid> { player },
                new Dictionary<NetUserId, bool>(),
                challenge,
                new StationWareChallengeComponent());

            SEntMan.EventBus.RaiseLocalEvent(challenge, ref end);
        });

        await Server.WaitRunTicks(1);
    }
}
