using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using System.Text;
using System.Threading.Tasks;
using System;

class Program
{
    // Список деканату (друга колекція для Join)
    static readonly List<Student> _students = new()
    {
        new("Андрієнко Марія", "ІП-21"),
        new("Бондар Іван", "ІП-21"),
        new("Василенко Олена", "ІП-21"),
        new("Гриценко Петро", "ІП-22"),
        new("Дмитренко Софія", "ІП-22"),
        new("Коваль Андрій", "ІП-22"),
        new("Мельник Юлія", "КН-21"),
        new("Савченко Дарина", "КН-21"),
        new("Ткаченко Олег", "КН-21"), // без жодної оцінки (граничний випадок)
        new("Шевчук Максим", "КН-21"),
    };

    static List<Grade> _grades = new();

    // Українське порядкове сортування (І, Є, Ї на своїх місцях)
    static readonly StringComparer _ukrainian =
        StringComparer.Create(CultureInfo.GetCultureInfo("uk-UA"), ignoreCase: false);

    static readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    static async Task Main()
    {
        Console.OutputEncoding = Encoding.UTF8;

        if (OperatingSystem.IsWindows())
        {
            Console.InputEncoding = Encoding.Unicode; // щоб коректно читалася кирилиця
        }

        bool isRunning = true;

        while (isRunning)
        {
            Console.WriteLine();
            Console.WriteLine("=== Меню ===");
            Console.WriteLine("0. Вихід");
            Console.WriteLine("1. Завантажити оцінки (одночасно)");
            Console.WriteLine("2. Завантажити оцінки (послідовно)");
            Console.WriteLine("3. Рейтинг студентів");
            Console.WriteLine("4. Середній бал з предметів по групах");
            Console.WriteLine("5. Боржники");
            Console.WriteLine("6. Студенти групи з балом не нижче порогу");
            Console.WriteLine("7. Зберегти рейтинг у JSON");

            switch (ReadInt("Ваш вибір: ", 0, 7))
            {
                case 0:
                    isRunning = false;
                    break;
                case 1:
                    await LoadGradesAsync(parallel: true);
                    break;
                case 2:
                    await LoadGradesAsync(parallel: false);
                    break;
                case 3 when HasData():
                    ShowRating();
                    break;
                case 4 when HasData():
                    ShowSubjectAverages();
                    break;
                case 5 when HasData():
                    ShowDebtors();
                    break;
                case 6 when HasData():
                    ShowGroupByThreshold();
                    break;
                case 7 when HasData():
                    await SaveRatingAsync();
                    break;
            }
        }

        Console.WriteLine("Роботу завершено.");
    }

    static async Task LoadGradesAsync(bool parallel)
    {
        Console.WriteLine("Завантаження...");
        var sw = Stopwatch.StartNew();
        List<Grade>[] parts;

        if (parallel)
        {
            parts = await Task.WhenAll(
                DataSources.LoadMathAsync(),
                DataSources.LoadProgrammingAsync(),
                DataSources.LoadEnglishAsync());
        }
        else
        {
            parts = new[]
            {
                await DataSources.LoadMathAsync(),
                await DataSources.LoadProgrammingAsync(),
                await DataSources.LoadEnglishAsync()
            };
        }

        sw.Stop();
        _grades = parts.SelectMany(p => p).ToList();

        string mode = parallel ? "Одночасно" : "Послідовно";
        Console.WriteLine($"{mode}: отримано {_grades.Count} оцінок за {sw.ElapsedMilliseconds} мс.");
    }

    // Рейтинг будується від списку студентів, тому студент без оцінок не зникає
    static List<RatingRow> BuildRating() =>
        _students
            .GroupJoin(
                _grades,
                s => s.Name,
                g => g.StudentName,
                (s, grades) => new RatingRow(
                    s.Name,
                    s.Group,
                    grades.Any() ? grades.Average(g => g.Score) : null))
            .OrderByDescending(r => r.Average) // null опиняється в кінці
            .ThenBy(r => r.Name, _ukrainian)
            .ToList();

    static string FormatAverage(double? average) => average?.ToString("F2") ?? "немає оцінок";

    static void ShowRating()
    {
        int place = 1;

        foreach (RatingRow r in BuildRating())
        {
            Console.WriteLine($"{place++,2}. {r.Name} ({r.Group}): {FormatAverage(r.Average)}");
        }
    }

    static void ShowSubjectAverages()
    {
        // Query-синтаксис: join + групування за анонімним ключем
        var averages =
            from g in _grades
            join s in _students on g.StudentName equals s.Name
            group g.Score by new { s.Group, g.Subject } into bucket
            orderby bucket.Key.Group, bucket.Key.Subject
            select new
            {
                bucket.Key.Group,
                bucket.Key.Subject,
                Average = bucket.Average(),
                Count = bucket.Count()
            };

        foreach (var a in averages)
        {
            Console.WriteLine($"{a.Group}, {a.Subject}: {a.Average:F2} (оцінок: {a.Count})");
        }
    }

    static void ShowDebtors()
    {
        var debtors = _students
            .GroupJoin(
                _grades,
                s => s.Name,
                g => g.StudentName,
                (s, grades) => new { s.Name, s.Group, Grades = grades })
            .Where(x => x.Grades.Any(g => g.Score < 60))
            .OrderBy(x => x.Group)
            .ThenBy(x => x.Name, _ukrainian)
            .Select(x => new
            {
                x.Name,
                x.Group,
                Subjects = x.Grades.Where(g => g.Score < 60).Select(g => $"{g.Subject} ({g.Score})")
            })
            .ToList();

        if (!debtors.Any())
        {
            Console.WriteLine("Боржників немає.");
            return;
        }

        foreach (var d in debtors)
        {
            Console.WriteLine($"{d.Name} ({d.Group}): {string.Join(", ", d.Subjects)}");
        }
    }

    static void ShowGroupByThreshold()
    {
        string group = ReadLine("Група: ");

        if (!_students.Any(s => s.Group.Equals(group, StringComparison.OrdinalIgnoreCase)))
        {
            Console.WriteLine("Групу не знайдено.");
            return;
        }

        int threshold = ReadInt("Поріг (0-100): ", 0, 100);

        var found = BuildRating()
            .Where(r => r.Group.Equals(group, StringComparison.OrdinalIgnoreCase))
            .Where(r => r.Average >= threshold) // для null умова хибна
            .ToList();

        if (!found.Any())
        {
            Console.WriteLine("Студентів не знайдено.");
            return;
        }

        foreach (RatingRow r in found)
        {
            Console.WriteLine($"{r.Name}: {FormatAverage(r.Average)}");
        }
    }

    static async Task SaveRatingAsync()
    {
        var report = BuildRating()
            .Select((r, index) => new
            {
                Place = index + 1,
                r.Name,
                r.Group,
                Average = r.Average is double value ? Math.Round(value, 2) : (double?)null,
                Note = r.Average is null ? "немає оцінок" : ""
            })
            .ToList();

        string json = JsonSerializer.Serialize(report, _jsonOptions);

        try
        {
            await File.WriteAllTextAsync("rating.json", json);
            Console.WriteLine($"Рейтинг збережено: {Path.GetFullPath("rating.json")}");
        }
        catch (IOException ex)
        {
            Console.WriteLine($"Не вдалося зберегти звіт: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex) // немає прав на запис
        {
            Console.WriteLine($"Не вдалося зберегти звіт: {ex.Message}");
        }
    }

    static bool HasData()
    {
        if (_grades.Count > 0)
        {
            return true;
        }

        Console.WriteLine("Немає даних. Спочатку завантажте їх (пункт 1 або 2).");
        return false;
    }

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

public record Student(string Name, string Group);

public record Grade(string StudentName, string Subject, int Score);

// Рядок рейтингу; Average == null означає, що оцінок немає
public record RatingRow(string Name, string Group, double? Average);

// Асинхронні «джерела даних»: імітують сервери трьох кафедр
public static class DataSources
{
    public static async Task<List<Grade>> LoadMathAsync()
    {
        await Task.Delay(2000);
        const string subject = "Вища математика";

        return new List<Grade>
        {
            new("Андрієнко Марія", subject, 92),
            new("Бондар Іван", subject, 54),
            new("Василенко Олена", subject, 81),
            new("Гриценко Петро", subject, 67),
            new("Дмитренко Софія", subject, 95),
            new("Коваль Андрій", subject, 48),
            new("Мельник Юлія", subject, 76),
            new("Савченко Дарина", subject, 88),
        };
    }

    public static async Task<List<Grade>> LoadProgrammingAsync()
    {
        await Task.Delay(1500);
        const string subject = "Програмування";

        return new List<Grade>
        {
            new("Андрієнко Марія", subject, 96),
            new("Бондар Іван", subject, 72),
            new("Василенко Олена", subject, 85),
            new("Дмитренко Софія", subject, 90),
            new("Коваль Андрій", subject, 58),
            new("Мельник Юлія", subject, 82),
            new("Савченко Дарина", subject, 79),
            new("Шевчук Максим", subject, 63),
        };
    }

    public static async Task<List<Grade>> LoadEnglishAsync()
    {
        await Task.Delay(1200);
        const string subject = "Англійська мова";

        return new List<Grade>
        {
            new("Андрієнко Марія", subject, 89),
            new("Бондар Іван", subject, 65),
            new("Гриценко Петро", subject, 55),
            new("Дмитренко Софія", subject, 93),
            new("Коваль Андрій", subject, 70),
            new("Мельник Юлія", subject, 84),
            new("Савченко Дарина", subject, 91),
            new("Шевчук Максим", subject, 77),
        };
    }
}
