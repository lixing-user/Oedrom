using UnityEngine;
using Zenject;

[CreateAssetMenu(fileName = "TacticalRouteInstaller", menuName = "Installers/TacticalRouteInstaller")]
public class TacticalRouteInstaller : ScriptableObjectInstaller<TacticalRouteInstaller>
{
    [Header("留空代表此場景不啟用戰術路線模式")]
    [SerializeField] private RecommendedRouteConfig _routeConfig;

    public override void InstallBindings()
    {
        if (_routeConfig == null) return;

        Container.BindInstance(_routeConfig).IfNotBound();
        Container.Bind<TacticalRouteView>().FromComponentInHierarchy().AsSingle();
        Container.BindInterfacesAndSelfTo<TacticalRoutePresenter>().AsSingle().NonLazy();
    }
}