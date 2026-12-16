namespace CubicTycoon
{
    /// <summary>
    /// Implemented by energy producers (PowerGenerator) and consumers
    /// (ElectricFurnace, OreCrusher, AutoSawmill, WoodCutter, StoneCutter, RoostBreeder, RoostCollector, AE2).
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
    /// Implemented by StorageChest, StorageDrawer and industrial machines for item slot containers.
    /// </summary>
    public interface IItemContainer
    {
        bool TryInsertItem(ResourceType type, int amount);
        bool TryExtractItem(out ResourceType type, int maxAmount, out int extracted);
    }

    /// <summary>
    /// Ready for future Water Pumps, Cooling Loops, Steam Turbines, and Nuclear Reactor.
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
