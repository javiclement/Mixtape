using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YTDLPPortable
{
    public class NotifyBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }

    public enum TrackState
    {
        Pending,
        Downloading,
        Processing,
        Completed,
        Skipped,
        Error
    }

    public class TrackItem : NotifyBase
    {
        private int _number;
        private string _numberText;
        private string _title;
        private string _artist;
        private double _durationSeconds;
        private string _durationText;
        private string _url;
        private TrackState _state;
        private string _statusText;
        private double _progress;

        public int Number
        {
            get { return _number; }
            set
            {
                _number = value;
                _numberText = value.ToString("D2");
                OnPropertyChanged("Number");
                OnPropertyChanged("NumberText");
            }
        }

        public string NumberText
        {
            get { return _numberText; }
        }

        public string Title
        {
            get { return _title; }
            set { _title = value; OnPropertyChanged("Title"); }
        }

        public string Artist
        {
            get { return _artist; }
            set { _artist = value; OnPropertyChanged("Artist"); }
        }

        public double DurationSeconds
        {
            get { return _durationSeconds; }
            set
            {
                _durationSeconds = value;
                _durationText = FormatDuration(value);
                OnPropertyChanged("DurationSeconds");
                OnPropertyChanged("DurationText");
            }
        }

        public string DurationText
        {
            get { return _durationText; }
        }

        public string Url
        {
            get { return _url; }
            set { _url = value; OnPropertyChanged("Url"); }
        }

        public TrackState State
        {
            get { return _state; }
            set
            {
                _state = value;
                OnPropertyChanged("State");
                OnPropertyChanged("StatusForeground");
                OnPropertyChanged("StatusBackground");
                OnPropertyChanged("ShowProgress");
            }
        }

        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged("StatusText"); }
        }

        public double Progress
        {
            get { return _progress; }
            set { _progress = value; OnPropertyChanged("Progress"); }
        }

        public bool ShowProgress
        {
            get { return _state == TrackState.Downloading || _state == TrackState.Processing; }
        }

        public Brush StatusForeground
        {
            get
            {
                switch (_state)
                {
                    case TrackState.Downloading:
                        return CreateFrozenBrush(253, 164, 175); // soft rose
                    case TrackState.Processing:
                        return CreateFrozenBrush(252, 211, 77); // amber
                    case TrackState.Completed:
                    case TrackState.Skipped:
                        return CreateFrozenBrush(110, 231, 183); // emerald
                    case TrackState.Error:
                        return CreateFrozenBrush(252, 165, 165); // red
                    default:
                        return CreateFrozenBrush(148, 163, 184); // slate
                }
            }
        }

        public Brush StatusBackground
        {
            get
            {
                switch (_state)
                {
                    case TrackState.Downloading:
                        return CreateFrozenBrush(48, 244, 63, 94);
                    case TrackState.Processing:
                        return CreateFrozenBrush(40, 245, 158, 11);
                    case TrackState.Completed:
                    case TrackState.Skipped:
                        return CreateFrozenBrush(36, 16, 185, 129);
                    case TrackState.Error:
                        return CreateFrozenBrush(45, 239, 68, 68);
                    default:
                        return CreateFrozenBrush(28, 148, 163, 184);
                }
            }
        }

        private static Brush CreateFrozenBrush(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static Brush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        public static string FormatDuration(double seconds)
        {
            if (seconds <= 0) return "--:--";
            TimeSpan ts = TimeSpan.FromSeconds(Math.Round(seconds));
            if (ts.TotalHours >= 1.0)
            {
                return string.Format("{0}:{1:D2}:{2:D2}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            }
            return string.Format("{0:D2}:{1:D2}", ts.Minutes, ts.Seconds);
        }
    }

    public class AlbumInfo : NotifyBase
    {
        private string _title;
        private string _artist;
        private string _year;
        private string _kindLabel;
        private string _coverUrl;
        private string _coverResolution;
        private BitmapImage _coverImage;
        private string _sourceUrl;
        private ObservableCollection<TrackItem> _tracks;

        public AlbumInfo()
        {
            _tracks = new ObservableCollection<TrackItem>();
        }

        public string Title
        {
            get { return _title; }
            set { _title = value; OnPropertyChanged("Title"); }
        }

        public string Artist
        {
            get { return _artist; }
            set { _artist = value; OnPropertyChanged("Artist"); }
        }

        public string Year
        {
            get { return _year; }
            set { _year = value; OnPropertyChanged("Year"); OnPropertyChanged("HasYear"); }
        }

        public bool HasYear
        {
            get { return !string.IsNullOrWhiteSpace(_year); }
        }

        public string KindLabel
        {
            get { return _kindLabel; }
            set { _kindLabel = value; OnPropertyChanged("KindLabel"); }
        }

        public string CoverUrl
        {
            get { return _coverUrl; }
            set { _coverUrl = value; OnPropertyChanged("CoverUrl"); }
        }

        public string CoverResolution
        {
            get { return _coverResolution; }
            set { _coverResolution = value; OnPropertyChanged("CoverResolution"); }
        }

        public BitmapImage CoverImage
        {
            get { return _coverImage; }
            set { _coverImage = value; OnPropertyChanged("CoverImage"); OnPropertyChanged("HasCover"); }
        }

        public bool HasCover
        {
            get { return _coverImage != null; }
        }

        public string SourceUrl
        {
            get { return _sourceUrl; }
            set { _sourceUrl = value; OnPropertyChanged("SourceUrl"); }
        }

        public ObservableCollection<TrackItem> Tracks
        {
            get { return _tracks; }
            set { _tracks = value; OnPropertyChanged("Tracks"); OnPropertyChanged("SummaryText"); }
        }

        public string SummaryText
        {
            get
            {
                int count = _tracks != null ? _tracks.Count : 0;
                double totalSeconds = 0;
                if (_tracks != null)
                {
                    for (int i = 0; i < _tracks.Count; i++)
                    {
                        if (_tracks[i].DurationSeconds > 0)
                        {
                            totalSeconds += _tracks[i].DurationSeconds;
                        }
                    }
                }
                string trackLabel = count == 1 ? "1 pista" : string.Format("{0} pistas", count);
                if (totalSeconds <= 0) return trackLabel;

                TimeSpan total = TimeSpan.FromSeconds(Math.Round(totalSeconds));
                if (total.TotalHours >= 1.0)
                {
                    return string.Format("{0}  ·  {1} h {2} min", trackLabel, (int)total.TotalHours, total.Minutes);
                }
                return string.Format("{0}  ·  {1} min {2:D2} s", trackLabel, total.Minutes, total.Seconds);
            }
        }

        public void RefreshSummary()
        {
            OnPropertyChanged("SummaryText");
        }
    }

    public class UpdateCheckResult
    {
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public bool UpdateAvailable { get; set; }
        public string AssetName { get; set; }
        public string DownloadUrl { get; set; }
        public string Sha256SumsUrl { get; set; }
        public string ExpectedDigest { get; set; }
        public long AssetSize { get; set; }
        public bool IsZipPackage { get; set; }
    }

    public class UpdateProgressInfo
    {
        public string Stage { get; set; }
        public double Percent { get; set; }
        public bool IsIndeterminate { get; set; }
    }

    public class DownloadProgressInfo
    {
        public int CurrentTrackIndex { get; set; } // 1-based
        public int TotalTracks { get; set; }
        public double TrackPercent { get; set; }
        public double OverallPercent { get; set; }
        public string StatusMessage { get; set; }
        public string DetectedOutputFolder { get; set; }
        public TrackState? TrackStateUpdate { get; set; }
    }

    public class AppConfig
    {
        public string OutputDir { get; set; }
        public bool AutoMoveEnabled { get; set; }
        public string AutoMoveDir { get; set; }
        public bool NormalizeTagsEnabled { get; set; }

        public AppConfig()
        {
            NormalizeTagsEnabled = true;
            AutoMoveEnabled = false;
            AutoMoveDir = string.Empty;
        }
    }
}
