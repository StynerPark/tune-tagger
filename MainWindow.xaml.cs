using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace TuneTagger;

public partial class MainWindow : Window
{
    private static readonly string[] AudioExtensions = [".flac", ".mp3", ".m4a", ".mp4", ".wav", ".ogg"];
    private readonly AppState _state = new();
    private readonly BugsClient _bugs = new();
    private BugsAlbum? _album;
    private Point _trackDragStartPoint;
    private LocalTrack? _trackDragFile;
    private Point _fileDragStartPoint;
    private LocalTrack? _fileDragFile;
    private bool _multipleAlbumsDetected;

    public ObservableCollection<LocalTrack> LocalFiles => _state.LocalFiles;
    public ObservableCollection<SearchResult> SearchResults => _state.SearchResults;
    public ObservableCollection<BugsTrack> AlbumTracks => _state.AlbumTracks;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            AddPaths(paths, replaceExisting: true);
        }
    }

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Audio files|*.flac;*.mp3;*.m4a;*.mp4;*.wav;*.ogg|All files|*.*",
            Multiselect = true
        };
        if (dialog.ShowDialog(this) == true)
        {
            AddPaths(dialog.FileNames);
        }
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "음악 파일이 있는 폴더 선택" };
        if (dialog.ShowDialog(this) == true)
        {
            AddPaths([dialog.FolderName]);
        }
    }

    private void ClearFiles_Click(object sender, RoutedEventArgs e)
    {
        _state.LocalFiles.Clear();
        _multipleAlbumsDetected = false;
        SearchHintText.Visibility = Visibility.Collapsed;
        RenumberFiles();
        SetStatus("파일 목록 비움");
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(SearchBox.Text))
        {
            SearchHintText.Visibility = Visibility.Collapsed;
        }
    }

    private async void ResetTags_Click(object sender, RoutedEventArgs e)
    {
        if (LocalFiles.Count == 0)
        {
            SetStatus("초기화할 파일이 없음");
            return;
        }

        var result = MessageBox.Show(this,
            "목록의 모든 음악 파일 태그를 완전히 지울까요?\n이 작업은 파일에 바로 저장됩니다.",
            "Tag 초기화",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        ToggleUi(false);
        Progress.Value = 0;
        try
        {
            for (var i = 0; i < LocalFiles.Count; i++)
            {
                var local = LocalFiles[i];
                local.Status = "초기화 중";
                SetStatus($"Tag 초기화 중 {i + 1}/{LocalFiles.Count}: {local.FileName}");
                await TagWriter.ClearAsync(local.Path);
                local.RefreshTitleFromFile();
                local.Status = "초기화";
                Progress.Value = (i + 1) * 100.0 / LocalFiles.Count;
            }
            FilesGrid.Items.Refresh();
            SetStatus($"완료: {LocalFiles.Count}개 파일 Tag 초기화");
        }
        catch (Exception ex)
        {
            SetStatus("초기화 오류: " + ex.Message);
            MessageBox.Show(this, ex.ToString(), "Tag 초기화 오류", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            ToggleUi(true);
        }
    }

    private async void SearchAlbums_Click(object sender, RoutedEventArgs e)
    {
        if (IsAlbumId(SearchBox.Text.Trim()))
        {
            await LoadAlbumByIdAsync(SearchBox.Text.Trim());
            return;
        }
        await SearchAsync(SearchKind.Album);
    }

    private async void SearchTracks_Click(object sender, RoutedEventArgs e)
    {
        await SearchAsync(SearchKind.Track);
    }

    private async void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (IsAlbumId(SearchBox.Text.Trim()))
            {
                await LoadAlbumByIdAsync(SearchBox.Text.Trim());
                return;
            }
            await SearchAsync(SearchKind.Album);
        }
    }

    private async void LoadAlbumId_Click(object sender, RoutedEventArgs e)
    {
        var id = SearchBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(id))
        {
            SetStatus("앨범 ID를 검색창에 입력");
            return;
        }
        await LoadAlbumByIdAsync(id);
    }

    private async void SearchResults_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SearchResultsList.SelectedItem is SearchResult result)
        {
            await LoadAlbumAsync(result);
        }
    }

    private async void SearchResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SearchResultsList.SelectedItem is not SearchResult result || string.IsNullOrWhiteSpace(result.AlbumId))
        {
            SetCoverPreview(null);
            return;
        }

        try
        {
            var bytes = await _bugs.LoadAlbumCoverAsync(result.AlbumId);
            SetCoverPreview(bytes);
        }
        catch
        {
            SetCoverPreview(null);
        }
    }

    private async void LoadSelectedAlbum_Click(object sender, RoutedEventArgs e)
    {
        if (SearchResultsList.SelectedItem is SearchResult result)
        {
            await LoadAlbumAsync(result);
        }
    }

    private void AutoMatch_Click(object sender, RoutedEventArgs e)
    {
        AutoMatch();
    }

    private void ManualMatch_Click(object sender, RoutedEventArgs e)
    {
        if (FilesGrid.SelectedItem is not LocalTrack local || TracksGrid.SelectedItem is not BugsTrack track)
        {
            SetStatus("연결할 로컬 파일과 Bugs 트랙을 하나씩 선택");
            return;
        }
        SetMatch(local, track);
        SetStatus($"{local.FileName} -> {track.TrackNo}. {track.Title}");
    }

    private void Unmatch_Click(object sender, RoutedEventArgs e)
    {
        foreach (LocalTrack local in FilesGrid.SelectedItems.OfType<LocalTrack>())
        {
            SetMatch(local, null);
        }
        SetStatus("선택 파일 연결 해제");
    }

    private void MoveMatchUp_Click(object sender, RoutedEventArgs e)
    {
        ShiftSelectedMatch(-1);
    }

    private void MoveMatchDown_Click(object sender, RoutedEventArgs e)
    {
        ShiftSelectedMatch(1);
    }

    private async void ApplyTags_Click(object sender, RoutedEventArgs e)
    {
        if (_album is null)
        {
            SetStatus("먼저 Bugs 앨범을 불러와야 함");
            return;
        }

        var targets = LocalFiles.Where(f => f.MatchedTrack is not null).ToList();
        if (targets.Count == 0)
        {
            SetStatus("적용할 매칭 파일이 없음");
            return;
        }

        Progress.Value = 0;
        ToggleUi(false);
        try
        {
            for (var i = 0; i < targets.Count; i++)
            {
                var local = targets[i];
                local.Status = "가사/태그 적용 중";
                SetStatus($"적용 중 {i + 1}/{targets.Count}: {local.FileName}");
                await _bugs.EnsureLyricsAsync(local.MatchedTrack!);
                await TagWriter.WriteAsync(local.Path, _album, local.MatchedTrack!);
                local.CurrentTitle = local.MatchedTrack!.Title;
                local.RefreshTitleFromFile();
                FilesGrid.Items.Refresh();
                local.Status = "완료";
                Progress.Value = (i + 1) * 100.0 / targets.Count;
            }
            SetStatus($"완료: {targets.Count}개 파일 태그/가사 적용");
        }
        catch (Exception ex)
        {
            SetStatus("오류: " + ex.Message);
            MessageBox.Show(this, ex.ToString(), "적용 오류", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            ToggleUi(true);
        }
    }

    private void FilesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FilesGrid.SelectedItem is LocalTrack local && local.MatchedTrack is not null)
        {
            TracksGrid.SelectedItem = local.MatchedTrack;
            TracksGrid.ScrollIntoView(local.MatchedTrack);
        }
    }

    private void FilesGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _fileDragStartPoint = e.GetPosition(null);
        _fileDragFile = GetRowItem<LocalTrack>(e.OriginalSource as DependencyObject);
    }

    private void FilesGrid_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _fileDragFile is null)
        {
            return;
        }

        var current = e.GetPosition(null);
        if (Math.Abs(current.X - _fileDragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _fileDragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        try
        {
            var data = new DataObject(typeof(LocalTrack), _fileDragFile);
            DragDrop.DoDragDrop(FilesGrid, data, DragDropEffects.Move);
        }
        catch (Exception ex)
        {
            SetStatus("?쒕옒洹??ㅻ쪟: " + ex.Message);
        }
        finally
        {
            _fileDragFile = null;
        }
    }

    private void TracksGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _trackDragStartPoint = e.GetPosition(null);
        var sourceTrack = GetRowItem<BugsTrack>(e.OriginalSource as DependencyObject);
        _trackDragFile = sourceTrack?.AssignedFile;
    }

    private void TracksGrid_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _trackDragFile is null)
        {
            return;
        }

        var current = e.GetPosition(null);
        if (Math.Abs(current.X - _trackDragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _trackDragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        try
        {
            var data = new DataObject(typeof(LocalTrack), _trackDragFile);
            DragDrop.DoDragDrop(TracksGrid, data, DragDropEffects.Move);
        }
        catch (Exception ex)
        {
            SetStatus("드래그 오류: " + ex.Message);
        }
        finally
        {
            _trackDragFile = null;
        }
    }

    private void TracksGrid_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(LocalTrack)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void TracksGrid_Drop(object sender, DragEventArgs e)
    {
        try
        {
            if (e.Data.GetData(typeof(LocalTrack)) is not LocalTrack moving)
            {
                return;
            }

            var target = GetRowItem<BugsTrack>(e.OriginalSource as DependencyObject);
            if (target is null || moving.MatchedTrack == target)
            {
                return;
            }

            var source = moving.MatchedTrack;
            var displaced = target.AssignedFile;

            SetMatch(moving, target);
            if (source is not null && displaced is not null && displaced != moving)
            {
                SetMatch(displaced, source);
            }

            TracksGrid.SelectedItem = target;
            FilesGrid.Items.Refresh();
            e.Handled = true;
            SetStatus($"{target.TrackNo}. {target.Title} 위치로 파일 매칭 이동");
        }
        catch (Exception ex)
        {
            SetStatus("드롭 오류: " + ex.Message);
        }
    }

    private async Task SearchAsync(SearchKind kind)
    {
        var query = SearchBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            if (_multipleAlbumsDetected)
            {
                SetStatus("여러 앨범이 감지됨: 검색할 앨범명을 직접 입력하세요");
                SearchBox.Focus();
                return;
            }
            query = GuessSearchQuery();
            SearchBox.Text = query;
        }
        if (string.IsNullOrWhiteSpace(query))
        {
            SetStatus("검색어가 없음");
            return;
        }

        ToggleUi(false);
        SearchResults.Clear();
        SetStatus($"{(kind == SearchKind.Album ? "앨범" : "곡명")} 검색 중: {query}");
        try
        {
            var results = await _bugs.SearchAsync(kind, query);
            foreach (var result in results)
            {
                SearchResults.Add(result);
            }
            if (SearchResults.Count > 0)
            {
                SearchResultsList.SelectedIndex = 0;
                SearchResultsList.ScrollIntoView(SearchResults[0]);
            }
            SetStatus($"검색 결과 {SearchResults.Count}개");
        }
        catch (Exception ex)
        {
            SetStatus("검색 오류: " + ex.Message);
        }
        finally
        {
            ToggleUi(true);
        }
    }

    private async Task LoadAlbumAsync(SearchResult result)
    {
        if (string.IsNullOrWhiteSpace(result.AlbumId))
        {
            SetStatus("앨범 ID가 없는 결과");
            return;
        }

        ToggleUi(false);
        AlbumTracks.Clear();
        SetStatus($"앨범 로딩 중: {result.AlbumId}");
        try
        {
            _album = await _bugs.LoadAlbumAsync(result.AlbumId);
            foreach (var track in _album.Tracks)
            {
                AlbumTracks.Add(track);
            }
            AlbumTitleText.Text = $"{_album.Title} - {_album.AlbumArtist}";
            AlbumMetaText.Text = $"{_album.ReleaseDate} / {_album.Genre} / {_album.Publisher} / {_album.Distributor} / {_album.AlbumId}";
            AutoMatch();
            SetStatus($"앨범 로딩 완료: {_album.Tracks.Count}트랙");
        }
        catch (Exception ex)
        {
            SetStatus("앨범 로딩 오류: " + ex.Message);
        }
        finally
        {
            ToggleUi(true);
        }
    }

    private async Task LoadAlbumByIdAsync(string albumId)
    {
        albumId = Regex.Match(albumId, @"\d+").Value;
        if (string.IsNullOrWhiteSpace(albumId))
        {
            SetStatus("앨범 ID 숫자를 입력해야 함");
            return;
        }

        SearchResults.Clear();
        SearchResults.Add(new SearchResult
        {
            Kind = SearchKind.Album,
            AlbumId = albumId,
            Title = $"앨범 ID {albumId}",
            Artist = "직접 불러오기",
            ReleaseDate = ""
        });
        SearchResultsList.SelectedIndex = 0;
        await LoadAlbumAsync(SearchResults[0]);
    }

    private void AddPaths(IEnumerable<string> paths, bool replaceExisting = false)
    {
        var inputPaths = paths.ToList();
        var discoveredFiles = inputPaths.SelectMany(path =>
        {
            if (Directory.Exists(path))
            {
                return Directory.EnumerateFiles(path, "*.*", SearchOption.AllDirectories);
            }
            return File.Exists(path) ? [path] : Array.Empty<string>();
        })
        .Where(path => AudioExtensions.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant()))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(path => path, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

        if (discoveredFiles.Count == 0)
        {
            SetStatus("추가된 음악 파일 없음");
            return;
        }

        if (replaceExisting)
        {
            LocalFiles.Clear();
        }

        var files = discoveredFiles
            .Where(path => LocalFiles.All(f => !string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        foreach (var path in files)
        {
            LocalFiles.Add(LocalTrack.FromFile(path));
        }
        RenumberFiles();
        RefreshSearchContextFromFiles(discoveredFiles);
        SetStatus(replaceExisting ? $"{files.Count}개 파일로 목록 교체" : $"{files.Count}개 파일 추가");
    }

    private void RenumberFiles()
    {
        for (var i = 0; i < LocalFiles.Count; i++)
        {
            LocalFiles[i].Index = i + 1;
        }
    }

    private void SetMatch(LocalTrack local, BugsTrack? track)
    {
        if (local.MatchedTrack is not null && local.MatchedTrack.AssignedFile == local)
        {
            local.MatchedTrack.AssignFile(null);
        }

        if (track?.AssignedFile is not null && track.AssignedFile != local)
        {
            track.AssignedFile.Match(null);
        }

        local.Match(track);
        track?.AssignFile(local);
    }

    private void SwapAssignedFiles(BugsTrack source, BugsTrack target)
    {
        var moving = source.AssignedFile;
        if (moving is null)
        {
            return;
        }

        var displaced = target.AssignedFile;
        source.AssignFile(null);
        target.AssignFile(null);
        moving.Match(null);
        displaced?.Match(null);

        SetMatch(moving, target);
        if (displaced is not null)
        {
            SetMatch(displaced, source);
        }
    }

    private static T? GetRowItem<T>(DependencyObject? source) where T : class
    {
        while (source is not null)
        {
            if (source is DataGridRow row)
            {
                return row.Item as T;
            }
            try
            {
                source = VisualTreeHelper.GetParent(source);
            }
            catch
            {
                source = source is FrameworkElement element ? element.Parent as DependencyObject : null;
            }
        }
        return null;
    }

    private string GuessSearchQuery()
    {
        var first = LocalFiles.FirstOrDefault();
        if (first is null) return "";
        var parent = Directory.GetParent(first.Path)?.Name ?? first.FileName;
        return CleanName(RemoveLeadingDate(parent));
    }

    private void RefreshSearchContextFromFiles(IReadOnlyCollection<string> files)
    {
        var albumFolders = files
            .Select(path => Directory.GetParent(path)?.FullName)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        _multipleAlbumsDetected = albumFolders.Count > 1;
        var query = albumFolders.Count == 1
            ? CleanName(RemoveLeadingDate(new DirectoryInfo(albumFolders[0]!).Name))
            : "";

        RefreshSearchContext(query);
        SearchHintText.Visibility = _multipleAlbumsDetected ? Visibility.Visible : Visibility.Collapsed;
        SearchBox.ToolTip = _multipleAlbumsDetected
            ? "2개 이상의 앨범 폴더가 감지되었습니다. 검색할 앨범명을 직접 입력하세요."
            : "앨범명 또는 곡명 검색어";
    }

    private void RefreshSearchContext(string query)
    {
        SearchBox.Text = query;
        SearchResults.Clear();
        _album = null;
        AlbumTracks.Clear();
        AlbumTitleText.Text = "앨범을 선택하면 트랙 정보가 표시됨";
        AlbumMetaText.Text = "";
        SetCoverPreview(null);
    }

    private static string RemoveLeadingDate(string value)
    {
        return Regex.Replace(value, @"^\s*(?:19|20)\d{2}[.\-_/ ]\d{1,2}[.\-_/ ]\d{1,2}\s*", "", RegexOptions.CultureInvariant).Trim();
    }

    private void AutoMatch()
    {
        if (_album is null || LocalFiles.Count == 0)
        {
            return;
        }

        foreach (var file in LocalFiles)
        {
            SetMatch(file, null);
        }

        var unassignedTracks = _album.Tracks.ToList();

        // A tag track number is the strongest signal. When it is absent, use
        // the leading number in filenames such as "01. Title.flac".
        foreach (var file in LocalFiles)
        {
            var trackNo = file.TagTrackNumber > 0
                ? (int)file.TagTrackNumber
                : ParseLeadingTrackNumber(file.FileName);
            var numberedTrack = unassignedTracks.FirstOrDefault(t => t.TrackNo == trackNo);
            if (numberedTrack is null)
            {
                continue;
            }

            SetMatch(file, numberedTrack);
            unassignedTracks.Remove(numberedTrack);
        }

        // Files without a usable number are matched by the complete title.
        // Version markers such as Inst., Remix and Acoustic remain significant.
        foreach (var file in LocalFiles.Where(f => f.MatchedTrack is null))
        {
            var title = CleanName(System.IO.Path.GetFileNameWithoutExtension(file.FileName));
            var scored = unassignedTracks
                .Select(t => new { Track = t, Score = TitleMatchScore(title, CleanName(t.Title)) })
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Track.TrackNo)
                .FirstOrDefault();

            if (scored is not null && scored.Score >= 0.72)
            {
                SetMatch(file, scored.Track);
                unassignedTracks.Remove(scored.Track);
            }
        }
        SetStatus("자동 매칭 완료. 틀린 항목은 파일/트랙 선택 후 선택 연결로 수정");
    }

    private void ShiftSelectedMatch(int offset)
    {
        if (FilesGrid.SelectedItem is not LocalTrack local || _album is null)
        {
            SetStatus("파일을 하나 선택해야 함");
            return;
        }
        var currentIndex = local.MatchedTrack is null ? local.Index - 1 : _album.Tracks.IndexOf(local.MatchedTrack);
        var next = Math.Clamp(currentIndex + offset, 0, _album.Tracks.Count - 1);
        SetMatch(local, _album.Tracks[next]);
        TracksGrid.SelectedItem = _album.Tracks[next];
        SetStatus($"{local.FileName} -> {_album.Tracks[next].TrackNo}. {_album.Tracks[next].Title}");
    }

    private void ToggleUi(bool enabled)
    {
        IsEnabled = enabled;
        Progress.IsEnabled = true;
    }

    private void SetStatus(string message)
    {
        StatusText.Text = message;
    }

    private void SetCoverPreview(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0)
        {
            CoverPreview.Source = null;
            return;
        }

        using var stream = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        CoverPreview.Source = image;
    }

    private static string CleanName(string value)
    {
        value = WebUtility.HtmlDecode(value);
        value = Regex.Replace(value, @"\[[^\]]+\]|\([^\)]*(official|audio|mv|flac|mp3|320|24bit)[^\)]*\)", " ", RegexOptions.IgnoreCase);
        value = Regex.Replace(value, @"^\d+[\s._-]+", " ");
        value = Regex.Replace(value, @"\s+", " ");
        return value.Trim().ToLowerInvariant();
    }

    private static bool IsAlbumId(string value)
    {
        return Regex.IsMatch(value, @"^\s*\d{4,}\s*$");
    }

    private static double Similarity(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return 0;
        if (a.Contains(b) || b.Contains(a)) return 0.95;
        var aw = a.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var bw = b.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var common = aw.Intersect(bw).Count();
        var total = aw.Union(bw).Count();
        return total == 0 ? 0 : (double)common / total;
    }

    private static int ParseLeadingTrackNumber(string fileName)
    {
        var match = Regex.Match(System.IO.Path.GetFileNameWithoutExtension(fileName), @"^\s*(\d{1,3})(?=[\s._-])");
        return match.Success && int.TryParse(match.Groups[1].Value, out var number) ? number : 0;
    }

    private static double TitleMatchScore(string fileTitle, string trackTitle)
    {
        if (string.IsNullOrWhiteSpace(fileTitle) || string.IsNullOrWhiteSpace(trackTitle))
        {
            return 0;
        }

        if (string.Equals(fileTitle, trackTitle, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        var fileVersion = VersionMarker(fileTitle);
        var trackVersion = VersionMarker(trackTitle);
        if (!string.Equals(fileVersion, trackVersion, StringComparison.OrdinalIgnoreCase))
        {
            return 0.15;
        }

        return Similarity(fileTitle, trackTitle);
    }

    private static string VersionMarker(string title)
    {
        var markers = Regex.Matches(title,
                @"\b(inst(?:rumental)?|acoustic|remix|remaster(?:ed)?|live|radio edit|edit|version|karaoke)\b",
                RegexOptions.IgnoreCase)
            .Select(match => match.Value.ToLowerInvariant())
            .Distinct()
            .OrderBy(value => value);
        return string.Join("|", markers);
    }
}

public sealed class AppState
{
    public ObservableCollection<LocalTrack> LocalFiles { get; } = [];
    public ObservableCollection<SearchResult> SearchResults { get; } = [];
    public ObservableCollection<BugsTrack> AlbumTracks { get; } = [];
}

public enum SearchKind { Album, Track }

public sealed class LocalTrack : NotifyBase
{
    private int _index;
    private string _status = "대기";
    private string _currentTitle = "";
    private BugsTrack? _matchedTrack;

    public int Index { get => _index; set => Set(ref _index, value); }
    public required string Path { get; init; }
    public required string FileName { get; init; }
    public uint TagTrackNumber { get; init; }
    public string CurrentTitle { get => _currentTitle; set => Set(ref _currentTitle, value); }
    public BugsTrack? MatchedTrack { get => _matchedTrack; private set => Set(ref _matchedTrack, value); }
    public string MatchedLabel => MatchedTrack is null ? "" : $"{MatchedTrack.TrackNo}. {MatchedTrack.Title}";
    public string Status { get => _status; set => Set(ref _status, value); }

    public void Match(BugsTrack? track)
    {
        MatchedTrack = track;
        Status = track is null ? "대기" : "매칭됨";
        OnPropertyChanged(nameof(MatchedLabel));
    }

    public void RefreshTitleFromFile()
    {
        try
        {
            using var file = TagLib.File.Create(Path);
            CurrentTitle = file.Tag.Title ?? "";
        }
        catch
        {
            CurrentTitle = "";
        }
    }

    public static LocalTrack FromFile(string path)
    {
        var title = "";
        uint trackNumber = 0;
        try
        {
            using var file = TagLib.File.Create(path);
            title = file.Tag.Title ?? "";
            trackNumber = file.Tag.Track;
        }
        catch
        {
            title = "";
        }
        return new LocalTrack
        {
            Path = path,
            FileName = System.IO.Path.GetFileName(path),
            CurrentTitle = title,
            TagTrackNumber = trackNumber
        };
    }
}

public sealed class SearchResult
{
    public SearchKind Kind { get; init; }
    public string AlbumId { get; init; } = "";
    public string TrackId { get; init; } = "";
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string ReleaseDate { get; init; } = "";
    public string Display => $"{Title} - {Artist} ({ReleaseDate}) [{AlbumId}]";
}

public sealed class BugsAlbum
{
    public string AlbumId { get; init; } = "";
    public string Title { get; init; } = "";
    public string AlbumArtist { get; init; } = "";
    public string AlbumArtistId { get; init; } = "";
    public string ReleaseDate { get; init; } = "";
    public string Genre { get; init; } = "";
    public string Style { get; init; } = "";
    public string AlbumType { get; init; } = "";
    public string Publisher { get; init; } = "";
    public string Distributor { get; init; } = "";
    public string Description { get; init; } = "";
    public string AlbumLength { get; init; } = "";
    public string CoverUrl { get; init; } = "";
    public byte[]? CoverBytes { get; set; }
    public ObservableCollection<BugsTrack> Tracks { get; } = [];
}

public sealed class BugsTrack : NotifyBase
{
    private LocalTrack? _assignedFile;

    public string TrackId { get; init; } = "";
    public int TrackNo { get; init; }
    public int DiscNo { get; init; } = 1;
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string ArtistId { get; init; } = "";
    public bool IsTitleTrack { get; init; }
    public string SyncedLyrics { get; set; } = "";
    public string UnsyncedLyrics { get; set; } = "";
    public LocalTrack? AssignedFile { get => _assignedFile; private set => Set(ref _assignedFile, value); }
    public string AssignedFileName => AssignedFile?.FileName ?? "";

    public void AssignFile(LocalTrack? file)
    {
        AssignedFile = file;
        OnPropertyChanged(nameof(AssignedFileName));
    }
}

public sealed class BugsClient
{
    private readonly HttpClient _http = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(25)
    };

    public BugsClient()
    {
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 TuneTagger/1.0");
        _http.DefaultRequestHeaders.Referrer = new Uri("https://music.bugs.co.kr/");
    }

    public async Task<IReadOnlyList<SearchResult>> SearchAsync(SearchKind kind, string query)
    {
        var type = kind == SearchKind.Album ? "album" : "track";
        var url = $"https://m.bugs.co.kr/api/getSearchList?type={type}&query={Uri.EscapeDataString(query)}";
        using var doc = JsonDocument.Parse(await GetTextAsync(url));
        var results = new List<SearchResult>();
        foreach (var item in FindArrays(doc.RootElement, "list").SelectMany(ReadArray))
        {
            var album = Prop(item, "album");
            var artists = Prop(item, "artists");
            var artist = Text(item, "artist_nm");
            if (string.IsNullOrWhiteSpace(artist)) artist = Text(album, "artist_nm");
            if (string.IsNullOrWhiteSpace(artist)) artist = Text(artists, "artist_nm");

            var albumId = Text(album, "album_id");
            if (string.IsNullOrWhiteSpace(albumId)) albumId = Text(item, "album_id");

            results.Add(new SearchResult
            {
                Kind = kind,
                AlbumId = albumId,
                TrackId = Text(item, "track_id"),
                Title = WebUtility.HtmlDecode(Text(item, kind == SearchKind.Album ? "title" : "track_title", "album_title", "track_nm", "title")),
                Artist = WebUtility.HtmlDecode(artist),
                ReleaseDate = FormatDate(Text(item, "release_ymd", "release_date", "releaseDate"))
            });
        }
        results = results.Where(r => !string.IsNullOrWhiteSpace(r.AlbumId)).DistinctBy(r => r.AlbumId + r.TrackId).Take(60).ToList();
        if (results.Count == 0)
        {
            results.AddRange(await SearchHtmlAsync(kind, query));
        }
        return results;
    }

    private async Task<IReadOnlyList<SearchResult>> SearchHtmlAsync(SearchKind kind, string query)
    {
        var page = kind == SearchKind.Album ? "album" : "track";
        var html = await GetTextAsync($"https://music.bugs.co.kr/search/{page}?q={Uri.EscapeDataString(query)}");
        var results = new List<SearchResult>();
        var blocks = Regex.Matches(html, @"<tr[^>]*>(?<row>.*?</tr>)", RegexOptions.IgnoreCase | RegexOptions.Singleline)
            .Select(m => m.Groups["row"].Value)
            .Where(row => row.Contains("/album/", StringComparison.OrdinalIgnoreCase));

        foreach (var row in blocks)
        {
            var albumId = First(row, @"/album/(\d+)");
            var trackId = First(row, @"/track/(\d+)");
            var title = Html(First(row, @"<p\s+class=""title""[^>]*>.*?<a[^>]*>(.*?)</a>"));
            if (string.IsNullOrWhiteSpace(title))
            {
                title = Html(First(row, @"<a[^>]*href=""https://music\.bugs\.co\.kr/album/\d+""[^>]*>(.*?)</a>"));
            }
            if (string.IsNullOrWhiteSpace(title))
            {
                title = $"Album {albumId}";
            }

            var artist = Html(First(row, @"<p\s+class=""artist""[^>]*>(.*?)</p>"));
            var date = Html(First(row, @"<time[^>]*>(.*?)</time>"));
            results.Add(new SearchResult
            {
                Kind = kind,
                AlbumId = albumId,
                TrackId = trackId,
                Title = title,
                Artist = artist,
                ReleaseDate = date
            });
        }

        results = results.Where(r => !string.IsNullOrWhiteSpace(r.AlbumId)).DistinctBy(r => r.AlbumId + r.TrackId).Take(60).ToList();
        if (results.Count > 0)
        {
            return results;
        }

        var albumIds = Regex.Matches(html, @"/album/(\d+)", RegexOptions.IgnoreCase)
            .Select(m => m.Groups[1].Value)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct()
            .Take(30)
            .ToList();

        foreach (var albumId in albumIds)
        {
            try
            {
                var album = await LoadAlbumAsync(albumId);
                results.Add(new SearchResult
                {
                    Kind = kind,
                    AlbumId = albumId,
                    Title = string.IsNullOrWhiteSpace(album.Title) ? $"Album {albumId}" : album.Title,
                    Artist = album.AlbumArtist,
                    ReleaseDate = album.ReleaseDate
                });
            }
            catch
            {
                results.Add(new SearchResult
                {
                    Kind = kind,
                    AlbumId = albumId,
                    Title = $"Album {albumId}",
                    Artist = "",
                    ReleaseDate = ""
                });
            }
        }

        return results.DistinctBy(r => r.AlbumId).Take(60).ToList();
    }

    public async Task<BugsAlbum> LoadAlbumAsync(string albumId)
    {
        var html = await GetTextAsync($"https://music.bugs.co.kr/album/{albumId}");
        var artistCell = InfoCell(html, "아티스트");
        var album = new BugsAlbum
        {
            AlbumId = albumId,
            Title = AlbumName(html),
            AlbumArtist = Html(artistCell),
            AlbumArtistId = First(artistCell, @"/artist/(\d+)"),
            ReleaseDate = Html(InfoCell(html, "발매일")),
            Genre = Html(InfoCell(html, "장르")),
            Style = Html(InfoCell(html, "스타일")),
            AlbumType = Html(InfoCell(html, "유형")),
            Publisher = Html(InfoCell(html, "기획사")),
            Distributor = Html(InfoCell(html, "유통사")),
            Description = AlbumDescription(html),
            AlbumLength = Html(InfoCell(html, "재생 시간")),
            CoverUrl = NormalizeCover(First(html, @"<meta\s+property=""og:image""\s+content=""([^""]+)"""))
        };

        var rowPattern = new Regex(@"<tr[^>]*(?:trackid|track_id|data-track-id)\s*=\s*[""']?(?<id>\d+)[""']?[^>]*>(?<row>.*?)</tr>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var index = 0;
        foreach (Match match in rowPattern.Matches(html))
        {
            var row = match.Groups["row"].Value;
            var title = Html(First(row, @"<p\s+class=""title""[^>]*>.*?<a[^>]*>(.*?)</a>"));
            if (string.IsNullOrWhiteSpace(title))
            {
                title = Html(First(row, @"title\s*=\s*""([^""]+)"""));
            }
            if (string.IsNullOrWhiteSpace(title)) continue;

            var artist = Html(First(row, @"<p\s+class=""artist""[^>]*>(.*?)</p>"));
            if (string.IsNullOrWhiteSpace(artist)) artist = album.AlbumArtist;
            var trackText = Html(First(row, @"<p\s+class=""trackIndex""[^>]*>.*?<em>(.*?)</em>"));
            if (string.IsNullOrWhiteSpace(trackText))
            {
                trackText = Html(First(row, @"<td\s+class=""track"".*?>(.*?)</td>"));
            }
            var trackNo = int.TryParse(trackText, out var parsed) ? parsed : ++index;
            if (trackNo > index) index = trackNo;
            album.Tracks.Add(new BugsTrack
            {
                TrackId = match.Groups["id"].Value,
                TrackNo = trackNo,
                DiscNo = 1,
                Title = title,
                Artist = artist,
                ArtistId = First(row, @"/artist/(\d+)"),
                IsTitleTrack = row.Contains("titleTrack", StringComparison.OrdinalIgnoreCase) || row.Contains("타이틀곡", StringComparison.OrdinalIgnoreCase)
            });
        }

        if (album.Tracks.Count == 0)
        {
            foreach (var trackId in Regex.Matches(html, @"/track/(\d+)", RegexOptions.IgnoreCase)
                         .Select(m => m.Groups[1].Value)
                         .Distinct()
                         .Take(200))
            {
                var hit = html.IndexOf($"/track/{trackId}", StringComparison.OrdinalIgnoreCase);
                var start = Math.Max(0, hit - 1200);
                var length = Math.Min(2600, html.Length - start);
                var row = html.Substring(start, length);
                var title = Html(First(row, @"title=""([^""]+)"""));
                if (string.IsNullOrWhiteSpace(title))
                {
                    title = Html(First(row, @"<p\s+class=""title""[^>]*>.*?<a[^>]*>(.*?)</a>"));
                }
                if (string.IsNullOrWhiteSpace(title)) continue;
                var artist = Html(First(row, @"<p\s+class=""artist""[^>]*>(.*?)</p>"));
                var trackText = Html(First(row, @"<p\s+class=""trackIndex""[^>]*>.*?<em>(.*?)</em>"));
                var trackNo = int.TryParse(trackText, out var parsed) ? parsed : album.Tracks.Count + 1;
                album.Tracks.Add(new BugsTrack
                {
                    TrackId = trackId,
                    TrackNo = trackNo,
                    DiscNo = 1,
                    Title = title,
                    Artist = string.IsNullOrWhiteSpace(artist) ? album.AlbumArtist : artist,
                    ArtistId = First(row, @"/artist/(\d+)")
                });
            }
        }

        if (!string.IsNullOrWhiteSpace(album.CoverUrl))
        {
            try { album.CoverBytes = await GetBytesAsync(album.CoverUrl); } catch { }
        }
        if (album.Tracks.Count == 0)
        {
            throw new InvalidOperationException($"앨범 {albumId}에서 트랙 목록을 찾지 못함");
        }
        return album;
    }

    public async Task<byte[]?> LoadAlbumCoverAsync(string albumId)
    {
        if (string.IsNullOrWhiteSpace(albumId)) return null;
        var html = await GetTextAsync($"https://music.bugs.co.kr/album/{albumId}");
        var coverUrl = NormalizeCover(First(html, @"<meta\s+property=""og:image""\s+content=""([^""]+)"""));
        if (string.IsNullOrWhiteSpace(coverUrl))
        {
            coverUrl = NormalizeCover(First(html, @"<img[^>]+src=""([^""]*album/images/[^""]+)"""));
        }
        return string.IsNullOrWhiteSpace(coverUrl) ? null : await GetBytesAsync(coverUrl);
    }

    public async Task EnsureLyricsAsync(BugsTrack track)
    {
        if (!string.IsNullOrWhiteSpace(track.SyncedLyrics) || string.IsNullOrWhiteSpace(track.TrackId)) return;

        try
        {
            var syncedJson = await GetTextAsync($"https://music.bugs.co.kr/player/lyrics/T/{track.TrackId}");
            track.SyncedLyrics = ConvertSyncedLyrics(ExtractLyrics(syncedJson));
        }
        catch { }

        try
        {
            var plainJson = await GetTextAsync($"https://music.bugs.co.kr/player/lyrics/N/{track.TrackId}");
            track.UnsyncedLyrics = ExtractLyrics(plainJson).Replace("\\n", Environment.NewLine);
        }
        catch { }
    }

    private static string ExtractLyrics(string json)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var element in Walk(doc.RootElement))
        {
            if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("lyrics", out var lyrics))
            {
                return lyrics.GetString() ?? "";
            }
        }
        return "";
    }

    private async Task<string> GetTextAsync(string url)
    {
        var bytes = await GetBytesAsync(url);
        return Encoding.UTF8.GetString(bytes);
    }

    private async Task<byte[]> GetBytesAsync(string url)
    {
        var current = new Uri(url);
        for (var i = 0; i < 8; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
            request.Headers.TryAddWithoutValidation("Accept", "text/html,application/json,image/avif,image/webp,image/apng,*/*;q=0.8");
            request.Headers.TryAddWithoutValidation("Accept-Language", "ko-KR,ko;q=0.9,en-US;q=0.8,en;q=0.7");
            request.Headers.Referrer = new Uri("https://music.bugs.co.kr/");
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is not null)
            {
                current = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(current, response.Headers.Location);
                continue;
            }
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync();
        }
        throw new InvalidOperationException("리다이렉트를 너무 많이 따라감");
    }

    private static string ConvertSyncedLyrics(string bugs)
    {
        var lines = new List<string>();
        foreach (var part in bugs.Split('\uFF03', StringSplitOptions.RemoveEmptyEntries))
        {
            var split = part.Split('|', 2);
            if (split.Length != 2 || !double.TryParse(split[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds)) continue;
            var time = TimeSpan.FromSeconds(seconds);
            lines.Add($"[{(int)time.TotalMinutes:00}:{time.Seconds:00}.{time.Milliseconds / 10:00}]{split[1]}");
        }
        return lines.Count == 0 ? "" : "[by:Bugs]" + Environment.NewLine + string.Join(Environment.NewLine, lines);
    }

    private static IEnumerable<JsonElement> FindArrays(JsonElement element, string name)
    {
        foreach (var node in Walk(element))
        {
            if (node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array)
            {
                yield return list;
            }
        }
    }

    private static IEnumerable<JsonElement> ReadArray(JsonElement array)
    {
        foreach (var item in array.EnumerateArray()) yield return item;
    }

    private static IEnumerable<JsonElement> Walk(JsonElement element)
    {
        yield return element;
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                foreach (var child in Walk(prop.Value)) yield return child;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                foreach (var child in Walk(item)) yield return child;
            }
        }
    }

    private static JsonElement Prop(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;
    }

    private static string Text(JsonElement element, params string[] names)
    {
        if (element.ValueKind == JsonValueKind.Undefined) return "";
        foreach (var name in names)
        {
            if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value))
            {
                if (value.ValueKind == JsonValueKind.String) return value.GetString() ?? "";
                if (value.ValueKind == JsonValueKind.Number) return value.ToString();
            }
        }
        return "";
    }

    private static string First(string text, string pattern)
    {
        var match = Regex.Match(text, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return match.Success ? match.Groups[1].Value : "";
    }

    private static string InfoCell(string html, string label)
    {
        var pattern = $@"<th[^>]*>\s*{Regex.Escape(label)}\s*</th>\s*<td[^>]*>(?<value>.*?)</td>";
        var match = Regex.Match(html, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return match.Success ? match.Groups["value"].Value : "";
    }

    private static string AlbumName(string html)
    {
        var name = JsonLdString(html, "name");
        if (!string.IsNullOrWhiteSpace(name)) return name;
        name = First(html, @"<title>(.*?)\s*-\s*벅스</title>");
        if (!string.IsNullOrWhiteSpace(name)) return Html(name);
        name = First(html, @"<meta\s+property=""og:title""\s+content=""([^""]+)""");
        name = Regex.Replace(Html(name), @"\s*-\s*벅스\s*$", "", RegexOptions.IgnoreCase).Trim();
        return name;
    }

    private static string AlbumDescription(string html)
    {
        var description = JsonLdString(html, "description");
        if (!string.IsNullOrWhiteSpace(description)) return CleanText(description);
        return Html(First(html, @"<div[^>]*class=""albumContents""[^>]*>(.*?)</div>"));
    }

    private static string JsonLdString(string html, string key)
    {
        foreach (Match script in Regex.Matches(html, @"<script[^>]*type=""application/ld\+json""[^>]*>(?<json>.*?)</script>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            var json = script.Groups["json"].Value.Trim();
            var match = Regex.Match(json, $@"""{Regex.Escape(key)}""\s*:\s*""(?<value>(?:\\.|[^""\\])*)""", RegexOptions.Singleline);
            if (!match.Success) continue;
            try
            {
                return JsonSerializer.Deserialize<string>("\"" + match.Groups["value"].Value + "\"") ?? "";
            }
            catch
            {
                return WebUtility.HtmlDecode(match.Groups["value"].Value);
            }
        }
        return "";
    }

    private static string Html(string text)
    {
        text = Regex.Replace(text, "<br\\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<.*?>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        text = WebUtility.HtmlDecode(text);
        return CleanText(text);
    }

    private static string CleanText(string text)
    {
        text = WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, @"[ \t\r\n]+", " ");
        return text.Trim();
    }

    private static string FormatDate(string value)
    {
        if (value.Length == 8 && value.All(char.IsDigit))
        {
            return $"{value[..4]}.{value.Substring(4, 2)}.{value.Substring(6, 2)}";
        }
        return value;
    }

    private static string NormalizeCover(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "";
        return Regex.Replace(WebUtility.HtmlDecode(url), @"/\d+/", "/1000/");
    }
}

public static class BugsAlbumExtensions
{
    public static BugsAlbum WithTitle(this BugsAlbum album, string title)
    {
        var next = new BugsAlbum
        {
            AlbumId = album.AlbumId,
            Title = title,
            AlbumArtist = album.AlbumArtist,
            ReleaseDate = album.ReleaseDate,
            Genre = album.Genre,
            Style = album.Style,
            AlbumType = album.AlbumType,
            Publisher = album.Publisher,
            Distributor = album.Distributor,
            Description = album.Description,
            CoverUrl = album.CoverUrl,
            CoverBytes = album.CoverBytes
        };
        foreach (var track in album.Tracks) next.Tracks.Add(track);
        return next;
    }
}

public static class TagWriter
{
    public static Task ClearAsync(string path)
    {
        return Task.Run(() =>
        {
            using var file = TagLib.File.Create(path);
            file.RemoveTags(file.TagTypes);
            file.Save();
        });
    }

    public static Task WriteAsync(string path, BugsAlbum album, BugsTrack track)
    {
        return Task.Run(() =>
        {
            using var file = TagLib.File.Create(path);
            file.Tag.Title = track.Title;
            file.Tag.Album = album.Title;
            file.Tag.Performers = SplitArtists(track.Artist);
            file.Tag.AlbumArtists = SplitArtists(album.AlbumArtist);
            file.Tag.Disc = (uint)Math.Max(1, track.DiscNo);
            if (!string.IsNullOrWhiteSpace(album.Genre)) file.Tag.Genres = [album.Genre];
            file.Tag.Comment = "지니뮤직";
            if (album.CoverBytes is { Length: > 0 })
            {
                file.Tag.Pictures =
                [
                    new TagLib.Picture(new TagLib.ByteVector(album.CoverBytes))
                    {
                        Type = TagLib.PictureType.FrontCover,
                        Description = "Cover",
                        MimeType = "image/jpeg"
                    }
                ];
            }

            WriteCustomFields(file, album, track);
            file.Save();

            var basePath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, System.IO.Path.GetFileNameWithoutExtension(path));
            if (!string.IsNullOrWhiteSpace(track.SyncedLyrics))
            {
                File.WriteAllText(basePath + ".lrc", track.SyncedLyrics, new UTF8Encoding(false));
            }
        });
    }

    private static void WriteCustomFields(TagLib.File file, BugsAlbum album, BugsTrack track)
    {
        var fields = new Dictionary<string, string>
        {
            ["ALBUM"] = album.Title,
            ["ALBUMARTIST"] = album.AlbumArtist,
            ["ALBUMDESCRIPTION"] = album.Description,
            ["ALBUMLENGTH"] = album.AlbumLength,
            ["ALBUMTITLE"] = album.Title,
            ["ALBUMTYPE"] = album.AlbumType,
            ["ARTIST"] = track.Artist,
            ["BUGSALBUMARTISTID"] = album.AlbumArtistId,
            ["BUGSALBUMID"] = album.AlbumId,
            ["BUGSARTISTID"] = track.ArtistId,
            ["BUGSTRACKID"] = track.TrackId,
            ["COMMENT"] = "지니뮤직",
            ["COPYRIGHT"] = "해당곡의 저작권자",
            ["DISCNUMBER"] = track.DiscNo.ToString(),
            ["DISCTOTAL"] = "1",
            ["DISTRIBUTER"] = album.Distributor,
            ["ENCODEDBY"] = "Merging Technologies Album Publishing",
            ["GENRE"] = album.Genre,
            ["LYRICS"] = track.SyncedLyrics,
            ["PUBLISHER"] = album.Publisher,
            ["STYLE"] = album.Style,
            ["TITLE"] = track.Title,
            ["TITLETRACK"] = track.IsTitleTrack ? "O" : "",
            ["TRACK"] = track.TrackNo.ToString(),
            ["TRACKTOTAL"] = album.Tracks.Count.ToString(),
            ["UNSYNCEDLYRICS"] = track.UnsyncedLyrics,
            ["WWW"] = "http://www.genie.co.kr",
            ["YEAR"] = album.ReleaseDate
        };

        if (file.GetTag(TagLib.TagTypes.Xiph, false) is TagLib.Ogg.XiphComment xiph)
        {
            RemoveXiphAliases(xiph);
            foreach (var (key, value) in fields.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)))
            {
                xiph.SetField(key, value);
            }
        }

        if (file.GetTag(TagLib.TagTypes.Id3v2, false) is TagLib.Id3v2.Tag id3)
        {
            foreach (var (key, value) in fields.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)))
            {
                var frame = TagLib.Id3v2.UserTextInformationFrame.Get(id3, key, true);
                frame.Text = [value];
            }
        }
    }

    private static void RemoveXiphAliases(TagLib.Ogg.XiphComment xiph)
    {
        foreach (var key in new[]
        {
            "TRACKNUMBER", "TOTALTRACKS", "TRACKTOTAL", "TRACK",
            "DATE", "YEAR",
            "DISCNUMBER", "DISCTOTAL", "TOTALDISCS", "DISC",
            "LYRICS", "UNSYNCEDLYRICS"
        })
        {
            xiph.RemoveField(key);
        }
    }

    private static string[] SplitArtists(string value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split([",", ";", " & "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static uint ParseYear(string value)
    {
        return uint.TryParse(Regex.Match(value, @"\d{4}").Value, out var year) ? year : 0;
    }
}

public abstract class NotifyBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged(string name)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    protected bool Set<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}
