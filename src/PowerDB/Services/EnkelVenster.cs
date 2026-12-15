using System.IO.Pipes;

namespace PowerDB.Services;

public static class EnkelVenster
{
    const string Naam = "PowerDB.EnkelVenster";
    static Mutex? _mutex;
    static readonly CancellationTokenSource Stop = new();

    public static bool Neem()
    {
        var mutexNaam = OperatingSystem.IsWindows() ? @"Local\" + Naam : Naam;
        _mutex = new Mutex(false, mutexNaam);
        try
        {
            if (_mutex.WaitOne(0))
                return true;
        }
        catch (AbandonedMutexException)
        {
            return true;
        }

        Signaleer();
        return false;
    }

    public static void Luister(Action activeer)
    {
        var token = Stop.Token;
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var pijp = new NamedPipeServerStream(
                        Naam,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);
                    await pijp.WaitForConnectionAsync(token);
                    activeer();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine("Venster luisteren mislukt: " + ex.Message);
                    try
                    {
                        await Task.Delay(300, token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }, token);
    }

    public static void Sluit() => Stop.Cancel();

    static void Signaleer()
    {
        for (var i = 0; i < 20; i++)
        {
            try
            {
                using var pijp = new NamedPipeClientStream(".", Naam, PipeDirection.Out);
                pijp.Connect(150);
                pijp.WriteByte(1);
                return;
            }
            catch (Exception ex) when (ex is TimeoutException or IOException)
            {
                Thread.Sleep(100);
            }
        }
    }
}
