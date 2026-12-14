using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Common base class for all future industrial machines (Water Pump, Nuclear Reactor, Steam Turbine,
    /// AE2 Controller, Compressor, Chemical Plants, etc.).
    /// Automatically registers on FactoryTickManager (5 Hz) AND guarantees a NetworkNodeComponent
    /// so every new machine immediately inherits unlimited Network > Sub-Network > Channel logistics
    /// across Items, Energy & Fluids with zero boilerplate!
    /// </summary>
    [RequireComponent(typeof(NetworkNodeComponent))]
    public abstract class NetworkMachineBase : MonoBehaviour, IFactoryTickable
    {
        public NetworkNodeComponent NetworkNode { get; private set; }

        protected virtual void Awake()
        {
            NetworkNode = NetworkNodeComponent.EnsureOn(gameObject, GetMachineDisplayName());
        }

        protected virtual void OnEnable()
        {
            FactoryTickManager.Register(this);
        }

        protected virtual void OnDisable()
        {
            FactoryTickManager.Unregister(this);
        }

        public abstract string GetMachineDisplayName();
        public abstract void OnFactoryTick(float tickDelta);
    }
}
