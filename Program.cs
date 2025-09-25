using System.Collections.Concurrent;

class Program
{
    delegate void AlarmAction();

    class Alarm
    {
        public DateTime Time { get; set; }
        public int SnoozeMinutes { get; set; }
        public Alarm(DateTime time, int snoozeMinutes)
        {
            Time = time;
            SnoozeMinutes = snoozeMinutes;
        }
    }

    static List<Alarm> alarms = new();
    static Timer? alarmTimer;
    static Alarm? currentAlarm = null;

    static List<AlarmAction> enabledActions = new();
    static List<int> snoozeOptions = new() { 5, 10, 15 };

    static readonly AlarmAction soundAction = () => Console.Beep(1000, 500);
    static readonly AlarmAction messageAction = () => Console.WriteLine("wake up");

    static readonly ConcurrentQueue<Alarm> alarmQueue = new();
    static readonly ManualResetEvent alarmEvent = new(false);

    static void Main()
    {
        enabledActions.Add(soundAction);
        enabledActions.Add(messageAction);

        while (true)
        {
            if (alarmQueue.TryDequeue(out var alarmToHandle))
            {
                alarmEvent.Reset();
                HandleAlarmOnMainThread(alarmToHandle);
                continue;
            }

            ShowMenu();
        }
    }

    static void ShowMenu()
    {
        Console.Clear();
        Console.WriteLine("==== Wekker Menu ====");
        Console.WriteLine("1. Add alarm time");
        Console.WriteLine("2. Toggle sound ({0})", enabledActions.Contains(soundAction) ? "ON" : "OFF");
        Console.WriteLine("3. Toggle message ({0})", enabledActions.Contains(messageAction) ? "ON" : "OFF");
        Console.WriteLine("4. Show alarms");
        Console.WriteLine("5. Remove alarm");
        Console.WriteLine("6. Exit");
        Console.WriteLine("=====================");
        Console.Write("Choose an option: ");

        var input = ReadInputWithAlarmCheck();
        if (input == null) return; // alarm triggered, handled elsewhere

        switch (input)
        {
            case "1":
                AddAlarmTime();
                break;
            case "2":
                ToggleAction(soundAction);
                break;
            case "3":
                ToggleAction(messageAction);
                break;
            case "4":
                ShowAlarms();
                break;
            case "5":
                RemoveAlarm();
                break;
            case "6":
                Environment.Exit(0);
                break;
        }
    }

    static string? ReadInputWithAlarmCheck()
    {
        string buffer = "";
        while (true)
        {
            if (alarmQueue.TryDequeue(out var alarmToHandle))
            {
                alarmEvent.Reset();
                HandleAlarmOnMainThread(alarmToHandle);
                return null;
            }

            if (Console.KeyAvailable)
            {
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter)
                {
                    Console.WriteLine();
                    return buffer;
                }
                else if (key.Key == ConsoleKey.Backspace && buffer.Length > 0)
                {
                    buffer = buffer.Substring(0, buffer.Length - 1);
                    Console.Write("\b \b");
                }
                else
                {
                    buffer += key.KeyChar;
                    Console.Write(key.KeyChar);
                }
            }

            Thread.Sleep(50);
        }
    }

    static void AddAlarmTime()
    {
        Console.Write("Enter alarm time (HH:mm): ");
        var input = ReadInputWithAlarmCheck();
        if (input == null) return;

        if (DateTime.TryParse(input, out var time))
        {
            var alarmTime = DateTime.Today.Add(time.TimeOfDay);
            if (alarmTime < DateTime.Now)
                alarmTime = alarmTime.AddDays(1);

            Console.WriteLine("Available snooze timers (minutes):");
            snoozeOptions.Sort();
            for (int i = 0; i < snoozeOptions.Count; i++)
            {
                Console.WriteLine("{0}. {1} min", i + 1, snoozeOptions[i]);
            }
            Console.WriteLine("{0}. Add new snooze timer", snoozeOptions.Count + 1);
            Console.Write("Select snooze timer: ");
            var snoozeInput = ReadInputWithAlarmCheck();
            if (snoozeInput == null) return;

            int snooze = snoozeOptions[0];
            if (int.TryParse(snoozeInput, out int option))
            {
                if (option >= 1 && option <= snoozeOptions.Count)
                {
                    snooze = snoozeOptions[option - 1];
                }
                else if (option == snoozeOptions.Count + 1)
                {
                    Console.Write("Enter new snooze duration (minutes): ");
                    var newSnoozeInput = ReadInputWithAlarmCheck();
                    if (newSnoozeInput == null) return;
                    if (int.TryParse(newSnoozeInput, out int newSnooze) && newSnooze > 0)
                    {
                        if (!snoozeOptions.Contains(newSnooze))
                        {
                            snoozeOptions.Add(newSnooze);
                            snoozeOptions.Sort();
                        }
                        snooze = newSnooze;
                    }
                    else
                    {
                        Console.WriteLine("Invalid snooze duration. Using default.");
                    }
                }
            }

            alarms.Add(new Alarm(alarmTime, snooze));
            alarms = alarms.OrderBy(a => a.Time).ToList();
            ScheduleNextAlarm();
            Console.WriteLine("Alarm set for: " + alarmTime.ToString("HH:mm") + $" (Snooze: {snooze} min)");
        }
        else
        {
            Console.WriteLine("Invalid time.");
        }
        Console.WriteLine("Press any key to continue...");
        Console.ReadKey(true);
    }

    static void ToggleAction(AlarmAction action)
    {
        if (enabledActions.Contains(action))
            enabledActions.Remove(action);
        else
            enabledActions.Add(action);
    }

    static void ScheduleNextAlarm()
    {
        alarmTimer?.Dispose();
        if (alarms.Count == 0)
            return;

        var now = DateTime.Now;
        var nextAlarm = alarms.OrderBy(a => a.Time).First();
        long interval = (long)(nextAlarm.Time - now).TotalMilliseconds;
        if (interval < 0) interval = 0;

        alarmTimer = new Timer(_ =>
        {
            alarmQueue.Enqueue(nextAlarm);
            alarmEvent.Set();
        }, null, interval, Timeout.Infinite);

        currentAlarm = nextAlarm;
    }

    static void HandleAlarmOnMainThread(Alarm alarm)
    {
        currentAlarm = alarm;

        Console.Clear();
        Console.WriteLine("=== ALARM! ===");
        Console.WriteLine("Alarm time: " + alarm.Time.ToString("HH:mm"));

        foreach (var action in enabledActions)
            action();

        bool alarmHandled = false;
        while (!alarmHandled)
        {
            Console.WriteLine();
            Console.WriteLine("1. Stop alarm");
            Console.WriteLine("2. Snooze ({0} min)", alarm.SnoozeMinutes);
            Console.Write("Choose an option: ");
            var choice = ReadInputWithAlarmCheck();
            if (choice == null) return;

            switch (choice)
            {
                case "1":
                    alarms.Remove(alarm);
                    alarmHandled = true;
                    break;
                case "2":
                    var snoozeTime = DateTime.Now.AddMinutes(alarm.SnoozeMinutes);
                    alarms.Add(new Alarm(snoozeTime, alarm.SnoozeMinutes));
                    alarms.Remove(alarm);
                    alarms = alarms.OrderBy(a => a.Time).ToList();
                    Console.WriteLine("Snoozed for {0} minutes.", alarm.SnoozeMinutes);
                    alarmHandled = true;
                    break;
                default:
                    Console.WriteLine("Invalid option.");
                    break;
            }
        }

        Console.WriteLine("Press any key to continue...");
        Console.ReadKey(true);
        Console.Clear();
        ScheduleNextAlarm();
    }

    static void ShowAlarms()
    {
        Console.WriteLine("Scheduled alarms:");
        if (alarms.Count == 0)
        {
            Console.WriteLine("No alarms set.");
        }
        else
        {
            foreach (var alarm in alarms)
            {
                Console.WriteLine($"{alarm.Time:yyyy-MM-dd HH:mm} (Snooze: {alarm.SnoozeMinutes} min)");
            }
        }
        Console.WriteLine("Press any key to continue...");
        Console.ReadKey(true);
    }

    static void RemoveAlarm()
    {
        if (alarms.Count == 0)
        {
            Console.WriteLine("No alarms to remove.");
            Console.WriteLine("Press any key to continue...");
            Console.ReadKey(true);
            return;
        }

        Console.WriteLine("Select alarm to remove:");
        for (int i = 0; i < alarms.Count; i++)
        {
            var alarm = alarms[i];
            Console.WriteLine($"{i + 1}. {alarm.Time:yyyy-MM-dd HH:mm} (Snooze: {alarm.SnoozeMinutes} min)");
        }
        Console.Write("Enter number: ");
        var input = ReadInputWithAlarmCheck();
        if (input == null) return;

        bool isNumber = int.TryParse(input, out int index);
        bool isInRange = index >= 1 && index <= alarms.Count;

        if (isNumber && isInRange)
        {
            alarms.RemoveAt(index - 1);
            Console.WriteLine("Alarm removed.");
            ScheduleNextAlarm();
        }
        else
        {
            Console.WriteLine("Invalid selection.");
        }
        Console.WriteLine("Press any key to continue...");
        Console.ReadKey(true);
    }
}
