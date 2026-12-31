using UnityEngine;
using Zenject;

public class GeneralBattleInstaller : MonoInstaller
{
    public override void InstallBindings()
    {
        #region Camera Control
        Container.BindInterfacesAndSelfTo<CameraPresenterS>().FromComponentInHierarchy().AsSingle();
        Container.BindInterfacesAndSelfTo<CameraInputService>().AsSingle();

        // 綁定鏡頭震動轉接器
        Container.Bind<ICameraShakeService>()
            .To<CinemachineCameraShakeService>()
            .FromComponentInHierarchy()
            .AsSingle();
        #endregion

        #region Lighting System
        Container.Bind<IBoardLightingView>().To<BoardLightingView>().FromComponentInHierarchy().AsSingle();
        Container.BindInterfacesTo<BattleFlowLightingDirector>().AsSingle();
        #endregion

        #region UI Elements
        // 主遊戲介面綁定
        Container.Bind<OptionPanel>().FromComponentInHierarchy().AsSingle();
        Container.Bind<OptionPanelHandler>().FromComponentInHierarchy().AsSingle();
        Container.Bind<SettingButtonView>().FromComponentInHierarchy().AsSingle();

        Container.Bind<GuidePanelView>().FromComponentInHierarchy().AsSingle();
        Container.BindInterfacesAndSelfTo<GuidePanelPresenter>().AsSingle();

        Container.BindInterfacesAndSelfTo<GameFlowViewS>().FromComponentInHierarchy().AsSingle();
        Container.Bind<GameFlowPresenterS>().FromComponentInHierarchy().AsSingle();

        Container.BindInterfacesAndSelfTo<BattleEndSequencer>().AsSingle();
        Container.Bind<BattleEndTransitionSet>().FromComponentInHierarchy().AsSingle();

        // 資源容器介面綁定
        BindResourceContainer<SupplyContainer>("SupplyContainer");
        BindResourceContainer<MoraleContainer>("MoraleContainer");
        BindResourceContainer<PopularityContainer>("PopularityContainer");


        // 純視覺優化
        Container.Bind<IDamageVignetteView>().To<DamageVignetteView>().FromComponentInHierarchy().AsSingle();
        Container.Bind<IScreenDamageEffectService>().To<ScreenDamageEffectService>().AsSingle();
        Container.BindInterfacesTo<PlayerDamageFeedbackPresenter>().AsSingle();

        Container.BindInterfacesAndSelfTo<UniversalCheckmateDirector>().AsSingle();
        Container.Bind<CheckmateUXView>().FromComponentInHierarchy().AsSingle();
        #endregion

        #region Signal Bindings
        // Game Flow Signal
        Container.DeclareSignal<GameStartedSignal>().OptionalSubscriber();
        Container.DeclareSignal<TurnChangedSignal>().OptionalSubscriber();
        Container.DeclareSignal<TurnEndedSignal>().OptionalSubscriber();
        Container.DeclareSignal<CheckmateOccurredSignal>().OptionalSubscriber();
        Container.DeclareSignal<CheckmateVisualCompletedSignal>().OptionalSubscriber();

        Container.DeclareSignal<CameraOpeningFinishedSignal>().OptionalSubscriber();
        Container.DeclareSignal<CameraModeChangedSignal>().OptionalSubscriber();
        Container.DeclareSignal<MarkTargetPieceSignal>().OptionalSubscriber();
        Container.DeclareSignal<EnemyVisualMoveCompletedSignal>().OptionalSubscriber();
        Container.DeclareSignal<ToggleHandDeckSignal>().OptionalSubscriber();
        Container.DeclareSignal<ChangeHandUIVisibilitySignal>().OptionalSubscriber();

        //null
        Container.DeclareSignal<PhaseEndRequestedSignal>().OptionalSubscriber();
        #endregion
    }

    #region SubContainer Binding (for Resource Containers)
    private void BindResourceContainer<T>(string prefabName) where T : ResourceContainerBase
    {
        Container.BindInterfacesAndSelfTo<T>()
                 .FromSubContainerResolve()
                 .ByNewPrefabResourceMethod(prefabName, InstallContainer)
                 .AsSingle();
    }
    private void InstallContainer(DiContainer container)
    {

    }
    #endregion
}