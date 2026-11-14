using System.Runtime;
using System.Windows.Threading;
using PlitkaWidgets.Interop;

namespace PlitkaWidgets.Services;

/// <summary>
/// Плитки 99% времени просто висят на рабочем столе. После старта (и после закрытия окон настроек/менеджера)
/// в памяти остаются страницы, нужные только для инициализации: разбор XAML, код старта, временные буферы.
/// Через несколько секунд простоя собираем мусор с уплотнением и отдаём неиспользуемые страницы ОС.
/// Если что-то понадобится снова — система подгрузит страницу с диска за микросекунды (SSD) или миллисекунды.
/// </summary>
internal static class MemoryTrim
{
    private static DispatcherTimer? _timer;

    public static void Schedule(Dispatcher dispatcher, TimeSpan delay)
    {
        _timer?.Stop();
        _timer = new DispatcherTimer(delay, DispatcherPriority.ApplicationIdle, (_, _) =>
        {
            _timer?.Stop();
            _timer = null;
            TrimNow();
        }, dispatcher);
        _timer.Start();
    }

    public static void TrimNow()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        Win32.SetProcessWorkingSetSize(Win32.GetCurrentProcess(), -1, -1);
    }
}
