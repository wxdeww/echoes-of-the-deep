using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

public class LeaderboardStorage : MonoBehaviour
{
    public static LeaderboardStorage Instance { get; private set; }

    [Serializable]
    public class DiveRecord
    {
        public string pilotCode;
        public bool victory;
        public float durationSeconds;
        public int crystalsCollected;
        public int scanPercent;
        public string dateText;
    }

    [Serializable]
    private class LeaderboardFile
    {
        public List<DiveRecord> records = new List<DiveRecord>();
    }

    [SerializeField] private int maxSavedRecords = 10;
    [SerializeField] private bool seedDefaultsIfEmpty = true;

    private const string FileName = "echoes_leaderboard.json";
    private LeaderboardFile _data = new LeaderboardFile();

    private string FilePath => Path.Combine(Application.persistentDataPath, FileName);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        Load();
    }

    public IReadOnlyList<DiveRecord> Records => _data.records;

    public void AddRecord(bool victory, float durationSeconds, int crystalsCollected, int scanPercent, string pilotCode = null)
    {
        int nextNum = _data.records.Count + 1;
        var entry = new DiveRecord
        {
            pilotCode = string.IsNullOrWhiteSpace(pilotCode) ? $"ПИЛОТ-{nextNum:00}" : pilotCode,
            victory = victory,
            durationSeconds = Mathf.Max(1f, durationSeconds),
            crystalsCollected = Mathf.Clamp(crystalsCollected, 0, 5),
            scanPercent = Mathf.Clamp(scanPercent, 0, 100),
            dateText = DateTime.Now.ToString("dd.MM")
        };

        _data.records.Add(entry);
        SortAndTrim();
        Save();
        Debug.Log($"[Leaderboard] Сохранена запись: {entry.pilotCode} | {(victory ? "ПОБЕДА" : "ПОТЕРЯ")} | {FormatTime(entry.durationSeconds)}");
    }

    /// <summary>Готовый текст таблицы рекордов для левого экрана в стартовом меню</summary>
    public string GetFormattedTable(int maxRows = 5)
    {
        var sb = new StringBuilder();
        sb.AppendLine("АРХИВ ПОГРУЖЕНИЙ");
        sb.AppendLine("-------------------------");

        if (_data.records.Count == 0)
        {
            sb.AppendLine("Записей пока нет.");
            return sb.ToString();
        }

        int count = Mathf.Min(maxRows, _data.records.Count);
        for (int i = 0; i < count; i++)
        {
            DiveRecord r = _data.records[i];
            string status = r.victory ? "ОК" : "СБОЙ";
            sb.AppendLine($"{i + 1}. {r.pilotCode} | {status} | {FormatTime(r.durationSeconds)} | К:{r.crystalsCollected}/5");
        }

        return sb.ToString();
    }

    private void Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath, Encoding.UTF8);
                var loaded = JsonUtility.FromJson<LeaderboardFile>(json);
                if (loaded != null && loaded.records != null)
                    _data = loaded;
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Leaderboard] Ошибка чтения рекордов: {ex.Message}");
            _data = new LeaderboardFile();
        }

        if (_data.records.Count == 0 && seedDefaultsIfEmpty)
        {
            _data.records.Add(new DiveRecord { pilotCode = "ЭКИПАЖ-01", victory = true, durationSeconds = 278f, crystalsCollected = 5, scanPercent = 100, dateText = "01.12" });
            _data.records.Add(new DiveRecord { pilotCode = "ЭКИПАЖ-02", victory = true, durationSeconds = 304f, crystalsCollected = 4, scanPercent = 100, dateText = "05.12" });
            _data.records.Add(new DiveRecord { pilotCode = "ЭКИПАЖ-03", victory = false, durationSeconds = 195f, crystalsCollected = 3, scanPercent = 60, dateText = "09.12" });
            SortAndTrim();
            Save();
        }
    }

    private void Save()
    {
        try
        {
            string json = JsonUtility.ToJson(_data, true);
            File.WriteAllText(FilePath, json, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Leaderboard] Ошибка записи рекордов: {ex.Message}");
        }
    }

    private void SortAndTrim()
    {
        _data.records.Sort((a, b) =>
        {
            int winCmp = b.victory.CompareTo(a.victory);
            if (winCmp != 0) return winCmp;

            int crystalCmp = b.crystalsCollected.CompareTo(a.crystalsCollected);
            if (crystalCmp != 0) return crystalCmp;

            return a.durationSeconds.CompareTo(b.durationSeconds);
        });

        if (_data.records.Count > maxSavedRecords)
            _data.records.RemoveRange(maxSavedRecords, _data.records.Count - maxSavedRecords);
    }

    private static string FormatTime(float seconds)
    {
        int total = Mathf.RoundToInt(seconds);
        return $"{total / 60:00}:{total % 60:00}";
    }

    [ContextMenu("Тест: Вывести таблицу в Console")]
    private void TestLogTable() => Debug.Log(GetFormattedTable());

    [ContextMenu("Очистить рекорды")]
    public void ClearAll()
    {
        _data.records.Clear();
        Save();
        Debug.Log("[Leaderboard] Таблица рекордов очищена.");
    }
}