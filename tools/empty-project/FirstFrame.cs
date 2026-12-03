// The empty project's answer to FlintHost's start-up line: logged when the first frame has been drawn.
using System.Collections;
using System.Globalization;
using UnityEngine;

public sealed class FirstFrame : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Begin() => new GameObject("FirstFrame").AddComponent<FirstFrame>();

    private IEnumerator Start()
    {
        yield return new WaitForEndOfFrame();
        var seconds = Time.realtimeSinceStartupAsDouble.ToString("F3", CultureInfo.InvariantCulture);
        Debug.Log($"FLINT_FIRST_SPRITES t={seconds} frame={Time.frameCount}");
    }
}
