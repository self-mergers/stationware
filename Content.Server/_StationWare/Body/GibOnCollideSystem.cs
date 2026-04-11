using Content.Shared.Gibbing;
using Content.Shared.Mobs.Components;
using Robust.Shared.Physics.Events;

namespace Content.Server._StationWare.Body;

public sealed class GibOnCollideSystem : EntitySystem
{
    [Dependency] private readonly GibbingSystem _gibbing = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        SubscribeLocalEvent<GibOnCollideComponent, StartCollideEvent>(OnCollide);
    }

    private void OnCollide(EntityUid uid, GibOnCollideComponent component, ref StartCollideEvent args)
    {
        var otherEnt = args.OtherEntity;
        if (!HasComp<MobStateComponent>(otherEnt))
            return;

        _gibbing.Gib(otherEnt);

        if (!component.AllowMultipleHits)
            Del(uid);
    }
}
