namespace PlitkaWidgets.Services;

/// <summary>
/// Один процесс на сеанс пользователя. Повторный запуск exe не убивает и не перезапускает хост
/// (как делал старый WidgetManager через Process.Kill), а просит работающую копию показать менеджер.
/// Связь — именованное событие в пространстве сеанса (Local\), без окон-ретрансляторов и широковещания.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\PlitkaWidgets.Host";
    private const string ShowEventName = @"Local\PlitkaWidgets.ShowManager";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _showEvent;
    private readonly RegisteredWaitHandle _wait;

    private SingleInstance(Mutex mutex, EventWaitHandle showEvent)
    {
        _mutex = mutex;
        _showEvent = showEvent;
        _wait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) => ShowManagerRequested?.Invoke(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public event Action? ShowManagerRequested;

    public static SingleInstance? TryAcquire()
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return null;
        }

        var ev = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        return new SingleInstance(mutex, ev);
    }

    public static void SignalShowManager()
    {
        if (EventWaitHandle.TryOpenExisting(ShowEventName, out var ev))
        {
            using (ev)
            {
                ev.Set();
            }
        }
    }

    public void Dispose()
    {
        _wait.Unregister(null);
        _showEvent.Dispose();
        try
        {
            _mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Мьютекс уже не наш (другой поток) — при выходе процесса ОС освободит его сама.
        }

        _mutex.Dispose();
    }
}
