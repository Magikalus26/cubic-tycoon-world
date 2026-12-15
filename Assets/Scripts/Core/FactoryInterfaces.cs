namespace CubicTycoon
{
    public enum FluxNodeKind
    {
        Plug = 0,       // Wireless High-Capacity Extractor Relay (Orange)
        Point = 1,      // Wireless High-Capacity Inserter Relay (Cyan)
        Controller = 2  // Global Network Energy Battery (+100,000 FE)
    }

    public enum LogisticsChannelDomain
    {
        Items = 0,
        Energy = 1,
        Fluids = 2
    }

    public enum NetworkTransferMode
    {
        Disabled = 0,
        Input = 1,         // Receives / Imports from channel
        Output = 2,        // Sends / Exports to channel
        Bidirectional = 3  // Input & Output (Chests, Batteries, Buffers)
    }

    /// <summary>
    /// Implemented by all energy producers (PowerGenerator), batteries (FluxNode Controller),
    /// and consumers (ElectricFurnace, OreCrusher, AutoSawmill, RoostBreeder, RoostCollector, future Nuclear/AE2).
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
    /// Implemented by StorageChest and all industrial machines for wireless item logistics.
    /// </summary>
    public interface IItemContainer
    {
        bool TryInsertItem(ResourceType type, int amount);
        bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted);
    }

    /// <summary>
    /// Ready for Water Pumps, Cooling Loops, Steam Turbines, and the Nuclear Reactor.
    /// </summary>
    public interface IFluidContainer
    {
        string FluidTypeId { get; }
        float FluidStored { get; }
        float FluidCapacity { get; }
        bool CanReceiveFluid { get; }
        bool CanExtractFluid { get; }
        float ReceiveFluid(string fluidId, float amount);
        float ExtractFluid(float maxAmount, out string fluidId);
    }
}
