using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// Audio settings tab: Master / Music / SFX volume sliders.
//
// Slider values are stored on SettingsManager, which persists them in
// PlayerPrefs, so they survive scene loads and restarts.
// Master is applied to AudioListener.volume immediately.
// Music and SFX are stored now and are ready to be routed to AudioMixer
// groups later; there is no mixer asset in the project yet.
//
// Put this on the "AudioPanel" object. Drag the three sliders in, then wire
// each slider's OnValueChanged to OnMaster / OnMusic / OnSfx.
// The settings manager is found automatically if the field is left empty.
public class AudioTab : MonoBehaviour
{
    [Header("Sliders")]
    [SerializeField] private Slider masterSlider;
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider sfxSlider;

    [Header("Value Labels (optional)")]
    [Tooltip("Text that shows the percentage next to each slider. Leave empty to skip.")]
    [SerializeField] private TMP_Text masterValue;
    [SerializeField] private TMP_Text musicValue;
    [SerializeField] private TMP_Text sfxValue;

    [Header("Settings")]
    [Tooltip("Leave empty to auto-find the SettingsManager.")]
    [SerializeField] private SettingsManager settings;

    // True once a slider moved, so the disk write happens when the tab closes
    // instead of on every pixel of a drag.
    private bool needsSave;

    private void OnEnable()
    {
        if (settings == null)
        {
            settings = SettingsManager.Instance;
        }

        // Sliders can be wired here instead of by hand in the Inspector.
        // The scene's sliders have no OnValueChanged listeners, so without
        // this the Audio tab's sliders would move and do nothing.
        HookSlider(masterSlider, OnMaster);
        HookSlider(musicSlider, OnMusic);
        HookSlider(sfxSlider, OnSfx);

        if (settings == null)
        {
            Debug.LogWarning("AudioTab: no SettingsManager found. Sliders will not persist.");
            return;
        }

        // Show the saved values without firing OnValueChanged.
        SetupSlider(masterSlider, settings.Master);
        SetupSlider(musicSlider, settings.Music);
        SetupSlider(sfxSlider, settings.Sfx);

        // Push the loaded master volume to the mixer immediately, so the tab
        // always reflects the volume that is actually in effect.
        AudioListener.volume = settings.Master;

        RefreshLabels();
    }

    private void OnDisable()
    {
        // Stop listening while the tab is closed. OnEnable hooks again, so
        // this also stops double callbacks after switching tabs repeatedly.
        UnhookSlider(masterSlider, OnMaster);
        UnhookSlider(musicSlider, OnMusic);
        UnhookSlider(sfxSlider, OnSfx);

        // One PlayerPrefs flush when the tab is left.
        if (needsSave && settings != null)
        {
            needsSave = false;
            settings.Save();
        }
    }

    // ---- slider hookup --------------------------------------------------

    // Listeners are cleared first so the same tab being enabled twice can
    // never stack two callbacks on one slider.
    private static void HookSlider(Slider slider, UnityAction<float> callback)
    {
        if (slider == null)
        {
            return;
        }

        slider.onValueChanged.RemoveListener(callback);
        slider.onValueChanged.AddListener(callback);
    }

    private static void UnhookSlider(Slider slider, UnityAction<float> callback)
    {
        if (slider == null)
        {
            return;
        }

        slider.onValueChanged.RemoveListener(callback);
    }

    // ---- slider callbacks (wire these in the Inspector) -----------------

    public void OnMaster(float value)
    {
        if (settings == null)
        {
            return;
        }

        settings.Master = Mathf.Clamp01(value);

        // Only master has something to drive today.
        AudioListener.volume = settings.Master;

        needsSave = true;
        RefreshLabels();
    }

    public void OnMusic(float value)
    {
        if (settings == null)
        {
            return;
        }

        settings.Music = Mathf.Clamp01(value);

        // No music source in the prototype yet; the value is saved for later.
        needsSave = true;
        RefreshLabels();
    }

    public void OnSfx(float value)
    {
        if (settings == null)
        {
            return;
        }

        settings.Sfx = Mathf.Clamp01(value);

        // AudioManager uses its own volumes; this is the value to multiply
        // by once a mixer group exists.
        needsSave = true;
        RefreshLabels();
    }

    // ---- helpers --------------------------------------------------------

    private static void SetupSlider(Slider slider, float value)
    {
        if (slider == null)
        {
            return;
        }

        // Unity sliders work in the same 0..1 range as our stored volumes.
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;

        // No callback: opening the tab must not rewrite the settings.
        slider.SetValueWithoutNotify(Mathf.Clamp01(value));
    }

    private void RefreshLabels()
    {
        if (settings == null)
        {
            return;
        }

        // 0.0 -> "0%", 0.85 -> "85%"
        SetLabel(masterValue, settings.Master);
        SetLabel(musicValue, settings.Music);
        SetLabel(sfxValue, settings.Sfx);
    }

    private static void SetLabel(TMP_Text label, float value)
    {
        if (label == null)
        {
            return;
        }

        label.text = Mathf.RoundToInt(value * 100f) + "%";
    }
}
