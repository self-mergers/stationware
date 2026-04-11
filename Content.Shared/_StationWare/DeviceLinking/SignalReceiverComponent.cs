using Robust.Shared.Serialization;

namespace Content.Shared._StationWare.DeviceLinking;

/// <summary>
/// Legacy compatibility component for old StationWare maps that still serialize
/// the removed SignalReceiver component. Runtime conveyor behavior is now handled
/// by DeviceLinkSink plus ConveyorController sink-port initialization.
/// </summary>
[RegisterComponent]
public sealed partial class SignalReceiverComponent : Component
{
    [DataField("inputs")]
    public Dictionary<string, List<string>> Inputs = new();
}
