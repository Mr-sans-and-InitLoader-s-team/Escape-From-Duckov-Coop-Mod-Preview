namespace EscapeFromDuckovCoopMod;

internal sealed class CoopUIInputBlocker : MonoBehaviour
{
    private void OnEnable() => Update();

    private void Update()
    {
        if (!SharedHomeEntry.MainMenuSceneActive) InputManager.DisableInput(gameObject);
    }

    private void OnDisable()
    {
        if (!SharedHomeEntry.MainMenuSceneActive && LevelManager.Instance && LevelManager.Instance.InputManager)
            InputManager.ActiveInput(gameObject);
    }
}
