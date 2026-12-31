using System;
using System.Collections;
using UnityEngine;
using Zenject;

public interface IRewindVisualPresenter
{
    IEnumerator PlayCoverIn();
    IEnumerator PlayCoverOut();
}

public class RewindVisualDirector : IRewindVisualPresenter
{
    [Inject] private RewindTransitionView _view;


    public IEnumerator PlayCoverIn()
    {
        Debug.Log("[RewindDirector] 播放遮罩淡入動畫 (進場)...");
        //_view.PlayRewindEffect(Team.White);
        if(_view != null)
        {
            yield return _view.PlayCoverInRoutine();
        }   
        yield return new WaitForSeconds(1.5f);
    }

    public IEnumerator PlayCoverOut()
    {
        Debug.Log("[RewindVisualPresenter] 撤除遮蔽動畫 (退場)...");

        bool done = false;
        //_view.FadeOutEffects(() => done = true);
        if (_view != null)
        {
            yield return _view.PlayCoverOutRoutine();
        }
    }
}


public struct RewindSequenceFinishedSignal { }