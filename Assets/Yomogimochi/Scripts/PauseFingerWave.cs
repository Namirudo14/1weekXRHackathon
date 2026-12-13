using UnityEngine;

public class PauseFingerWave : StateMachineBehaviour
{
    public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        SetWaves(animator, false);
    }

    public override void OnStateExit(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        SetWaves(animator, true);
    }

    private void SetWaves(Animator animator, bool on)
    {
        var waves = animator.GetComponentsInChildren<FingerWave>(true);

        foreach (var w in waves)
        {
            w.enabled = on;
        }
    }
}