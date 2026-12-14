namespace CubicTycoon
{
    public enum PipeKind
    {
        Item = 0,
        Energy = 1,
        Fluid = 2
    }

    public enum PipeEndpointMode
    {
        Disconnected = 0, // Grey
        Extract = 1,      // Orange (pulls from adjacent block into pipe network)
        Insert = 2        // Blue (pushes from pipe network into adjacent block)
    }

    /// <summary>
    /// Implemented by all energy producers (PowerGenerator) and consumers (ElectricFurnace, future machines).
    /// </summary>
    public interface IEnergyContainer
    {
        float EnergyStored { get; }
        float EnergyCapacity { get; }
        bool CanReceiveEnergy { get; }
        bool CanExtractEnergy { get; }
        float ReceiveEnergy(float amount);
        float ExtractEnergy(float maxAmount);
    }

    /// <summary>
    /// Implemented by StorageChest, ElectricFurnace, and PowerGenerator (Coal) for automated Pipe_Item logistics.
    /// </summary>
    public interface IItemContainer
    {
        bool TryInsertItem(ResourceType type, int amount);
        bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted);
    }
}
