using System;
using System.IO;

namespace KZip;

internal static class WriteAccess
{
    internal static string? Check(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return "目录不能为空。";
        }

        string full;

        try
        {
            full = Path.GetFullPath(directory);
        }
        catch (Exception ex)
        {
            return $"路径无效：{ex.Message}";
        }

        try
        {
            Directory.CreateDirectory(full);
        }
        catch (UnauthorizedAccessException)
        {
            return BuildMessage(full, "没有权限创建这个目录。");
        }
        catch (Exception ex)
        {
            return BuildMessage(full, $"无法创建目录：{ex.Message}");
        }

        var probe = Path.Combine(full, $".kzip-write-test-{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllText(probe, "kzip");
        }
        catch (UnauthorizedAccessException)
        {
            return BuildMessage(full, "目录存在但没有写入权限。");
        }
        catch (Exception ex)
        {
            return BuildMessage(full, $"无法写入文件：{ex.Message}");
        }
        finally
        {
            try
            {
                if (File.Exists(probe))
                {
                    File.Delete(probe);
                }
            }
            catch
            {
            }
        }

        return null;
    }

    private static string BuildMessage(string directory, string reason)
    {
        return $"这个目录不能写入：{Environment.NewLine}{directory}" +
               $"{Environment.NewLine}{Environment.NewLine}" +
               $"原因：{reason}{Environment.NewLine}{Environment.NewLine}" +
               $"请换一个目录，或用管理员权限重新运行后再试。" +
               $"{Environment.NewLine}（常见只读位置：Program Files、Windows、光盘/U 盘只读分区、" +
               $"被安全软件保护的文件夹）";
    }
}
