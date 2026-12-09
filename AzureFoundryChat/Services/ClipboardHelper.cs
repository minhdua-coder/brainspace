using System.Runtime.InteropServices;
using System.Windows;

namespace AzureFoundryChat.Services;

public static class ClipboardHelper
{
    /// <summary>Đặt text vào clipboard; thử lại vài lần vì clipboard Windows hay bị app khác giữ tạm thời.</summary>
    public static bool TrySetText(string text)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(text, copy: true);
                return true;
            }
            catch (ExternalException)
            {
                Thread.Sleep(50);
            }
        }
        return false;
    }
}
