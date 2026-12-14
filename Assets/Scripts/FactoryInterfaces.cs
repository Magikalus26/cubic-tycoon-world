namespace CubicTycoon
{
    public enum FluxNodeKind
    {
        Plug = 0,       // Wireless Transmitter / Auto-Extractor (Orange default)
        Point = 1,      // Wireless Receiver / Auto-Inserter (Cyan default)
        Controller = 2  // Central Network Core & 100,000 FE Global Battery
    }

    /// <summary>
    /// Implemented by all energy producers (PowerGenerator) and consumers (ElectricFurnace, OreCrusher, AutoSawmill, RoostBreeder, RoostCollector).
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
    /// Implemented by StorageChest and all industrial machines for wireless Flux Networks item logistics.
    /// </summary>
    public interface IItemContainer
    {
        bool TryInsertItem(ResourceType type, int amount);
        bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted);
    }

    /// <summary>
    /// Ready for Water Pumps, Cooling Loops, and the Nuclear Reactor (wireless Flux Fluid channels).
    /// </summary>
    public interface IFluidContainer
    {
        float FluidStored { get; }
        float FluidCapacity { get; }
        bool CanReceiveFluid { get; }
        bool CanExtractFluid { get; }
        float ReceiveFluid(float amount);
        float ExtractFluid(float maxAmount);
    }
}
