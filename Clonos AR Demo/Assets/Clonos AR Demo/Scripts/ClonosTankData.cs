using UnityEngine;

namespace Clonos.AR
{
    /// <summary>
    /// SIMULATED tank readings: there is no plant backend yet. A real feed should call <see cref="Publish"/>
    /// and disable this simulation.
    /// </summary>
    public sealed class ClonosTankData : MonoBehaviour
    {
        [SerializeField] bool simulate = true;
        [SerializeField] float refreshSeconds = 300f;

        ClonosModel model;

        void OnEnable()
        {
            ClonosEvents.ModelPlaced.Subscribe(OnPlaced);
            ClonosEvents.ModelRemoved.Subscribe(OnRemoved);
        }

        void OnDisable()
        {
            ClonosEvents.ModelPlaced.Unsubscribe(OnPlaced);
            ClonosEvents.ModelRemoved.Unsubscribe(OnRemoved);
            CancelInvoke();
        }

        void OnPlaced(ClonosModel placed)
        {
            model = placed;
            if (!simulate) return;
            Simulate();
            InvokeRepeating(nameof(Simulate), refreshSeconds, refreshSeconds);
        }

        void OnRemoved(bool _)
        {
            model = null;
            CancelInvoke();
        }

        void Simulate()
        {
            if (model == null) return;
            foreach (var asset in model.Assets)
            {
                if (!asset.HasLevel) continue;
                Publish(asset, Random.Range(30f, 90f), Random.Range(28f, 38f), Random.Range(1f, 1.6f), true);
            }
        }

        public static void Publish(ClonosAsset asset, float levelPercent, float temperature, float pressure, bool simulated)
        {
            asset.level = levelPercent;
            asset.temperature = temperature;
            asset.pressure = pressure;
            asset.simulated = simulated;
            ClonosEvents.TankLevelChanged.Raise(asset);
            ClonosEvents.AssetDataUpdated.Raise(asset);
        }
    }
}
