using System;
using System.Runtime.InteropServices;

namespace KZip;

public static class AmsiScanner
{
    private const int AmsiResultDetected = 32768;
    private const int ErrorNotFound = unchecked((int)0x80070103);

    public static (bool Available, string? Reason) Probe()
    {
        IntPtr context = IntPtr.Zero;
        try
        {
            var hr = AmsiInitialize("KZip", out context);
            if (hr == 0 && context != IntPtr.Zero)
            {
                AmsiUninitialize(context);
                return (true, null);
            }

            if (hr == ErrorNotFound)
            {
                return (false, "本机没有已注册的 AMSI 提供程序（杀毒软件未接入）。"
                             + "通常是 Windows Defender 被停用，或第三方杀软没有注册 AMSI 组件。");
            }

            return (false, $"AmsiInitialize 返回 0x{hr:X8}");
        }
        catch (DllNotFoundException)
        {
            return (false, "amsi.dll 不存在（需要 Windows 10/11）");
        }
        catch (EntryPointNotFoundException)
        {
            return (false, "amsi.dll 缺少入口点");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
        finally
        {
            if (context != IntPtr.Zero)
            {
                try { AmsiUninitialize(context); } catch {   }
            }
        }
    }

    public static bool IsAvailable
    {
        get
        {
            try
            {
                var hr = AmsiInitialize("KZip", out var context);
                if (hr != 0 || context == IntPtr.Zero)
                {
                    return false;
                }

                AmsiUninitialize(context);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public static AmsiScanOutcome ScanBytes(byte[] data, string contentName)
    {
        IntPtr context = IntPtr.Zero;
        try
        {
            var hr = AmsiInitialize("KZip", out context);
            if (hr != 0 || context == IntPtr.Zero)
            {
                return new AmsiScanOutcome(false, false, $"AmsiInitialize 0x{hr:X8}", 0);
            }

            hr = AmsiScanBuffer(context, data, (uint)data.Length, contentName, IntPtr.Zero, out var result);
            if (hr != 0)
            {
                return new AmsiScanOutcome(true, false, $"AmsiScanBuffer 0x{hr:X8}", result);
            }

            return new AmsiScanOutcome(true, result >= AmsiResultDetected, null, result);
        }
        catch (DllNotFoundException)
        {
            return new AmsiScanOutcome(false, false, "amsi.dll 不存在（需要 Windows 10/11）", 0);
        }
        catch (EntryPointNotFoundException)
        {
            return new AmsiScanOutcome(false, false, "amsi.dll 缺少入口点", 0);
        }
        catch (Exception ex)
        {
            return new AmsiScanOutcome(false, false, ex.Message, 0);
        }
        finally
        {
            if (context != IntPtr.Zero)
            {
                try
                {
                    AmsiUninitialize(context);
                }
                catch
                {
                }
            }
        }
    }

    [DllImport("amsi.dll", CharSet = CharSet.Unicode)]
    private static extern int AmsiInitialize(string appName, out IntPtr amsiContext);

    [DllImport("amsi.dll", CharSet = CharSet.Unicode)]
    private static extern int AmsiScanBuffer(IntPtr amsiContext, byte[] buffer, uint length,
        string contentName, IntPtr amsiSession, out int result);

    [DllImport("amsi.dll")]
    private static extern void AmsiUninitialize(IntPtr amsiContext);
}

public readonly record struct AmsiScanOutcome(bool Available, bool Detected, string? Error, int Result);
