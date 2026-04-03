using UnityEngine;
using UnityEngine.UI;

public class ScoreManager : MonoBehaviour
{
    [SerializeField] private Text scoreText;
    [SerializeField] private string textFormat = "Current score: {0}";
    [SerializeField] private int score;

    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip[] successClips;
    [SerializeField] private AudioClip[] failClips;

    public int Score => score;

    private void Awake()
    {
        UpdateText();
    }

    public void AddScore(int amount = 1)
    {
        score += amount;
        UpdateText();
        PlayRandomSuccess();
    }

    public void ResetScore()
    {
        score = 0;
        UpdateText();
    }

    public void PlayRandomSuccess()
    {
        PlayRandomFrom(successClips);
    }

    public void PlayRandomFail()
    {
        PlayRandomFrom(failClips);
    }

    private void PlayRandomFrom(AudioClip[] clips)
    {
        if (audioSource == null || clips == null || clips.Length == 0) return;
        int index = Random.Range(0, clips.Length);
        AudioClip clip = clips[index];
        if (clip == null) return;
        audioSource.PlayOneShot(clip);
    }

    private void UpdateText()
    {
        if (scoreText == null) return;
        scoreText.text = string.Format(textFormat, score);
    }
}

