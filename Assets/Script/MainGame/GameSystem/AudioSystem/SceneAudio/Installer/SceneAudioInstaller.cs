using UnityEngine;
using Zenject;

[CreateAssetMenu(fileName = "SceneAudioInstaller", menuName = "Installers/SceneAudioInstaller")]
public class SceneAudioInstaller : ScriptableObjectInstaller<SceneAudioInstaller>
{
    [Header("留空代表此場景不啟用該音效模組")]
    [SerializeField] private BoardAudioProfile _boardAudioProfile;
    [SerializeField] private PieceAudioProfile _pieceAudioProfile;
    [SerializeField] private CardAudioProfile _cardAudioProfile;

    public override void InstallBindings()
    {
        BindAudioModule<BoardAudioProfile, BoardAudioPresenter>(_boardAudioProfile);
        BindAudioModule<PieceAudioProfile, PieceAudioPresenter>(_pieceAudioProfile);
        BindAudioModule<CardAudioProfile, CardAudioPresenter>(_cardAudioProfile);
    }

    private void BindAudioModule<TProfile, TPresenter>(TProfile profile)
        where TProfile : ScriptableObject
    {
        if (profile == null) return;

        Container.BindInstance(profile).IfNotBound();
        Container.BindInterfacesAndSelfTo<TPresenter>().AsSingle().NonLazy();
    }
}