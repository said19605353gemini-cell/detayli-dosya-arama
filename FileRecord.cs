using System;
using System.ComponentModel;

namespace WizFileUltra
{
    public class FileRecord : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public ulong FileReferenceNumber { get; set; }
        public ulong ParentFileReferenceNumber { get; set; }
        public string Name { get; set; }
        public bool IsDirectory { get; set; }

        private long _size;
        public long Size
        {
            get => _size;
            set
            {
                if (_size != value)
                {
                    _size = value;
                    OnPropertyChanged(nameof(Size));
                    OnPropertyChanged(nameof(FormattedSize));
                }
            }
        }

        private DateTime _modifiedDate;
        public DateTime ModifiedDate
        {
            get => _modifiedDate;
            set
            {
                if (_modifiedDate != value)
                {
                    _modifiedDate = value;
                    OnPropertyChanged(nameof(ModifiedDate));
                    OnPropertyChanged(nameof(FormattedDate));
                }
            }
        }

        public string FullPath { get; set; }

        private string _extension;
        public string Extension
        {
            get
            {
                if (_extension == null)
                {
                    if (IsDirectory)
                    {
                        _extension = "<DIR>";
                    }
                    else
                    {
                        int idx = Name != null ? Name.LastIndexOf('.') : -1;
                        _extension = (idx > 0 && idx < Name.Length - 1) ? Name.Substring(idx).ToLowerInvariant() : "";
                    }
                }
                return _extension;
            }
        }

        public string DirectoryPath
        {
            get
            {
                if (string.IsNullOrEmpty(FullPath)) return "";
                int idx = FullPath.LastIndexOf('\\');
                if (idx == 2 && FullPath.Length >= 3 && FullPath[1] == ':')
                    return FullPath.Substring(0, 3);
                return idx > 0 ? FullPath.Substring(0, idx) : FullPath;
            }
        }

        public string FormattedSize
        {
            get
            {
                if (IsDirectory) return "";
                if (_size < 0) return "—";
                if (_size == 0) return "0 B";
                if (_size < 1024) return _size + " B";
                if (_size < 1024 * 1024) return (_size / 1024.0).ToString("N1") + " KB";
                if (_size < 1024L * 1024 * 1024) return (_size / (1024.0 * 1024.0)).ToString("N1") + " MB";
                return (_size / (1024.0 * 1024.0 * 1024.0)).ToString("N2") + " GB";
            }
        }

        public string FormattedDate => _modifiedDate > DateTime.MinValue ? _modifiedDate.ToString("yyyy-MM-dd HH:mm") : "";

        public void NotifyMetadataUpdated()
        {
            OnPropertyChanged(nameof(Size));
            OnPropertyChanged(nameof(FormattedSize));
            OnPropertyChanged(nameof(ModifiedDate));
            OnPropertyChanged(nameof(FormattedDate));
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
