using System;
using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;

namespace CaptureSMX.Services
{
    public static class ClipboardService
    {
        public static bool SetImageAndFile(BitmapSource image, string filePath)
        {
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    var data = new DataObject();
                    data.SetImage(image);
                    var files = new StringCollection { filePath };
                    data.SetFileDropList(files);
                    // Keep delayed rendering: the resident tray process serves the image + file list on demand.
                    Clipboard.SetDataObject(data, false);
                    return true;
                }
                catch (COMException) { Thread.Sleep(40); }
                catch (ExternalException) { Thread.Sleep(40); }
                catch { Thread.Sleep(40); }
            }
            return false;
        }

        public static bool SetText(string text)
        {
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    Clipboard.SetDataObject(text ?? "", false);
                    return true;
                }
                catch (COMException) { Thread.Sleep(40); }
                catch (ExternalException) { Thread.Sleep(40); }
                catch { Thread.Sleep(40); }
            }
            return false;
        }
    }
}
