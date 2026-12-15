using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    /// <summary>
    /// Implemented by all industrial machines, generators, conveyors, farms, and stations
    /// so they tick centrally at 5 Hz instead of running expensive per-frame Update() loops.
    /// </summary>
    public interface IFactoryTickable
    {
        void OnFactoryTick(float tickDelta);
    }

    /// <summary>
    /// Central anti-lag industrial simulation clock locked at 5 ticks/second (0.2s per tick)
    /// to preserve 60 FPS on iPhone 16e (Safari iOS / WebGL) as the player builds large factories.
    /// </summary>
    public class FactoryTickManager : MonoBehaviour
    {
        public const float TICK_INTERVAL = 0.20f; // 5 ticks per second

        public static FactoryTickManager Instance { get; private set; }

        public int ActiveTickableCount => _tickables.Count;
        public long TotalTicksExecuted { get; private set; }

        private readonly List<IFactoryTickable> _tickables = new List<IFactoryTickable>(128);
        private readonly List<IFactoryTickable> _pendingAdd = new List<IFactoryTickable>(16);
        private readonly List<IFactoryTickable> _pendingRemove = new List<IFactoryTickable>(16);
        private float _accumulator;
        private bool _isTicking;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static void Register(IFactoryTickable tickable)
        {
            if (tickable == null) return;
            EnsureInstance();
            Instance.RegisterInternal(tickable);
        }

        public static void Unregister(IFactoryTickable tickable)
        {
            if (tickable == null || Instance == null) return;
            Instance.UnregisterInternal(tickable);
        }

        private static void EnsureInstance()
        {
            if (Instance != null) return;
            var existing = FindAnyObjectByType<FactoryTickManager>();
            if (existing != null)
            {
                Instance = existing;
                return;
            }
            var go = new GameObject("FactoryTickManager");
            Instance = go.AddComponent<FactoryTickManager>();
        }

        private void RegisterInternal(IFactoryTickable tickable)
        {
            if (_isTicking)
            {
                _pendingRemove.Remove(tickable);
                if (!_tickables.Contains(tickable) && !_pendingAdd.Contains(tickable))
                    _pendingAdd.Add(tickable);
                return;
            }
            if (!_tickables.Contains(tickable))
                _tickables.Add(tickable);
        }

        private void UnregisterInternal(IFactoryTickable tickable)
        {
            if (_isTicking)
            {
                _pendingAdd.Remove(tickable);
                if (!_pendingRemove.Contains(tickable))
                    _pendingRemove.Add(tickable);
                return;
            }
            _tickables.Remove(tickable);
        }

        private void Update()
        {
            _accumulator += Time.deltaTime;
            // Cap catch-up to 2 ticks per frame so tab-switch spikes never freeze WebGL
            int maxTicksThisFrame = 2;
            while (_accumulator >= TICK_INTERVAL && maxTicksThisFrame > 0)
            {
                _accumulator -= TICK_INTERVAL;
                maxTicksThisFrame--;
                ExecuteSingleTick(TICK_INTERVAL);
            }
            if (_accumulator > TICK_INTERVAL * 2f)
                _accumulator = 0f;
        }

        public void ExecuteSingleTick(float tickDelta)
        {
            _isTicking = true;
            for (int i = 0; i < _tickables.Count; i++)
            {
                var item = _tickables[i];
                if (item != null)
                {
                    item.OnFactoryTick(tickDelta);
                }
            }
            _isTicking = false;
            TotalTicksExecuted++;

            // Flush deferred registrations/removals cleanly
            if (_pendingRemove.Count > 0)
            {
                for (int i = 0; i < _pendingRemove.Count; i++)
                    _tickables.Remove(_pendingRemove[i]);
                _pendingRemove.Clear();
            }
            if (_pendingAdd.Count > 0)
            {
                for (int i = 0; i < _pendingAdd.Count; i++)
                {
                    if (!_tickables.Contains(_pendingAdd[i]))
                        _tickables.Add(_pendingAdd[i]);
                }
                _pendingAdd.Clear();
            }
        }
    }
}
