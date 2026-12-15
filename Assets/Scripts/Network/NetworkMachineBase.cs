using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Common base class for all current & future industrial machines (CoalFurnace, WoodCutter,
    /// StoneCutter, Water Pump, Nuclear Reactor, Steam Turbine, Chemical Plants, etc.).
    /// Automatically registers on FactoryTickManager (5 Hz), guarantees NetworkNodeComponent
    /// for unlimited Network > Sub-Network > Channel logistics, AND guarantees MachineWorkingAnimator
    /// for lightweight 60 FPS 3D working animations!
    /// </summary>
    [RequireComponent(typeof(NetworkNodeComponent))]
    public abstract class NetworkMachineBase : MonoBehaviour, IFactoryTickable
    {
        public NetworkNodeComponent NetworkNode { get; private set; }
        public MachineWorkingAnimator WorkingAnimator { get; private set; }

        /// <summary>Override in derived machines to drive MachineWorkingAnimator & HUD Status LED.</summary>
        public virtual bool IsWorking => false;
        public virtual float WorkIntensity => IsWorking ? 1f : 0f;

        protected virtual void Awake()
        {
            NetworkNode = NetworkNodeComponent.EnsureOn(gameObject, GetMachineDisplayName());
            WorkingAnimator = GetComponent<MachineWorkingAnimator>();
            if (WorkingAnimator == null) WorkingAnimator = gameObject.AddComponent<MachineWorkingAnimator>();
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
