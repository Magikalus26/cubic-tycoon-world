using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Common lightweight base class for industrial machines (CoalFurnace, WoodCutter,
    /// StoneCutter, ChickenIncubator, ChickenBreederBlock, StorageDrawer, etc.).
    /// Automatically registers on FactoryTickManager (5 Hz) and guarantees MachineWorkingAnimator
    /// for smooth 60 FPS 3D working animations.
    /// </summary>
    public abstract class FactoryMachineBase : MonoBehaviour, IFactoryTickable
    {
        public MachineWorkingAnimator WorkingAnimator { get; private set; }

        /// <summary>Override in derived machines to drive MachineWorkingAnimator & HUD Status LED.</summary>
        public virtual bool IsWorking => false;
        public virtual float WorkIntensity => IsWorking ? 1f : 0f;

        protected virtual void Awake()
        {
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
