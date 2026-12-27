using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System;

class Program
{
    static void Main()
    {
        Console.OutputEncoding = Encoding.UTF8;

        if (OperatingSystem.IsWindows())
        {
            Console.InputEncoding = Encoding.Unicode; // щоб коректно читалася кирилиця
        }

        var playlist = new Playlist<Song>();
        playlist.Add(new Song("Трек 1", "Виконавець А", 210));
        playlist.Add(new Song("Трек 2", "Виконавець Б", 185));
        playlist.Add(new Song("Трек 3", "Виконавець В", 240));
        playlist.Add(new Song("Трек 4", "Виконавець Г", 198));

        var history = new List<string>();

        // Підписник 1 — іменований метод
        playlist.TrackStarted += PrintNowPlaying;

        // Підписник 2 — лямбда-вираз із замиканням на history
        playlist.TrackStarted += (sender, e) => history.Add($"{e.Track.Title} — {e.Track.Artist}");

        bool isRunning = true;

        while (isRunning)
        {
            Console.WriteLine();
            Console.WriteLine("=== Меню ===");
            Console.WriteLine("0. Вихід");
            Console.WriteLine("1. Додати трек");
            Console.WriteLine("2. Показати плейлист");
            Console.WriteLine("3. Наступний трек");
            Console.WriteLine("4. Обрати режим");
            Console.WriteLine("5. Показати історію прослуховування");

            switch (ReadInt("Ваш вибір: ", 0, 5))
            {
                case 0:
                    isRunning = false;
                    break;
                case 1:
                    AddSong(playlist);
                    break;
                case 2:
                    ShowPlaylist(playlist);
                    break;
                case 3:
                    if (!playlist.Next())
                    {
                        Console.WriteLine("Плейлист порожній.");
                    }
                    break;
                case 4:
                    ChooseMode(playlist);
                    break;
                case 5:
                    ShowHistory(history);
                    break;
            }
        }

        Console.WriteLine("Роботу завершено.");
    }

    static void PrintNowPlaying(object? sender, TrackStartedEventArgs<Song> e)
    {
        Console.WriteLine($"Зараз грає: {e.Track.Title} — {e.Track.Artist} " +
                          $"(№{e.Position + 1}, {FormatDuration(e.Track.DurationSeconds)})");
    }

    static void AddSong(Playlist<Song> playlist)
    {
        string title = ReadNonEmpty("Назва: ");
        string artist = ReadNonEmpty("Виконавець: ");
        int duration = ReadInt("Тривалість, с: ", 1, 36000);

        playlist.Add(new Song(title, artist, duration));
        Console.WriteLine($"Трек «{title}» додано.");
    }

    static void ShowPlaylist(Playlist<Song> playlist)
    {
        if (playlist.Count == 0)
        {
            Console.WriteLine("Плейлист порожній.");
            return;
        }

        int index = 0;

        playlist.ForEach(song =>
        {
            string marker = index == playlist.CurrentIndex ? ">" : " ";
            Console.WriteLine($"{marker} {index + 1}. {song.Title} — {song.Artist} " +
                              $"[{FormatDuration(song.DurationSeconds)}]");
            index++;
        });

        Console.WriteLine($"Загальна тривалість: {FormatDuration(playlist.GetTotalDuration())}");
    }

    static void ChooseMode(Playlist<Song> playlist)
    {
        Console.WriteLine("1 - по порядку, 2 - повтор треку, 3 - випадковий, 4 - у зворотному порядку");

        Func<int, int, int>? rule = ReadInt("Режим: ", 1, 4) switch
        {
            2 => (current, count) => current,
            3 => (current, count) => Random.Shared.Next(count),
            4 => (current, count) => (current - 1 + count) % count,
            _ => null // правило не задано: по порядку
        };

        playlist.SetNextTrackRule(rule);
        Console.WriteLine("Режим змінено.");
    }

    static void ShowHistory(List<string> history)
    {
        if (history.Count == 0)
        {
            Console.WriteLine("Історія порожня.");
            return;
        }

        int number = 1;
        history.ForEach(entry => Console.WriteLine($"{number++}. {entry}"));
    }

    static string FormatDuration(int seconds) => $"{seconds / 60}:{seconds % 60:D2}";

    static string ReadLine(string prompt)
    {
        Console.Write(prompt);
        string? input = Console.ReadLine();

        if (input is null) // потік введення закрито
        {
            Environment.Exit(0);
        }

        return input.Trim();
    }

    static string ReadNonEmpty(string prompt)
    {
        while (true)
        {
            string input = ReadLine(prompt);

            if (input.Length > 0)
            {
                return input;
            }

            Console.WriteLine("Значення не може бути порожнім.");
        }
    }

    static int ReadInt(string prompt, int min, int max)
    {
        while (true)
        {
            if (int.TryParse(ReadLine(prompt), out int value) && value >= min && value <= max)
            {
                return value;
            }

            Console.WriteLine($"Некоректне значення. Введіть ціле число від {min} до {max}.");
        }
    }
}

public interface IPlayable
{
    string Title { get; }
    int DurationSeconds { get; }
}

public class Song : IPlayable
{
    public string Title { get; }
    public string Artist { get; }
    public int DurationSeconds { get; }

    public Song(string title, string artist, int durationSeconds)
    {
        Title = title;
        Artist = artist;
        DurationSeconds = durationSeconds;
    }
}

public class TrackStartedEventArgs<T> : EventArgs
{
    public T Track { get; }
    public int Position { get; } // позиція в плейлисті, починаючи з 0

    public TrackStartedEventArgs(T track, int position)
    {
        Track = track;
        Position = position;
    }
}

public class Playlist<T> where T : IPlayable
{
    private readonly List<T> _tracks = new();

    private Func<int, int, int>? _nextTrackRule; // null — треки йдуть по порядку

    public event EventHandler<TrackStartedEventArgs<T>>? TrackStarted;

    public int Count => _tracks.Count;

    public int CurrentIndex { get; private set; }

    public void Add(T track) => _tracks.Add(track);

    public void SetNextTrackRule(Func<int, int, int>? rule) => _nextTrackRule = rule;

    // Повертає false, якщо плейлист порожній
    public bool Next()
    {
        if (_tracks.Count == 0)
        {
            return false;
        }

        int next = _nextTrackRule?.Invoke(CurrentIndex, _tracks.Count)
                   ?? (CurrentIndex + 1) % _tracks.Count;

        if (next < 0 || next >= _tracks.Count)
        {
            throw new InvalidOperationException($"Правило повернуло недопустиму позицію: {next}.");
        }

        CurrentIndex = next;
        OnTrackStarted(new TrackStartedEventArgs<T>(_tracks[next], next));
        return true;
    }

    public int GetTotalDuration()
    {
        int total = 0;

        foreach (T track in _tracks)
        {
            total += track.DurationSeconds;
        }

        return total;
    }

    public void ForEach(Action<T> action)
    {
        foreach (T track in _tracks)
        {
            action(track);
        }
    }

    protected virtual void OnTrackStarted(TrackStartedEventArgs<T> e) => TrackStarted?.Invoke(this, e);
}
