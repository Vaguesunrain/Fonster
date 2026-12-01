using Fonster.Services;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Fonster.ViewModels.Pages;

public partial class FoldersViewModel : ViewModelBase, IPlayableContext
{
    public IReadOnlyList<SongItem> GetPlayableSongs() => Library.VisibleSongs.ToList();
    public MusicLibraryService Library => MusicLibraryService.Instance;

    public async Task AddFolderAsync(string path)
    {
        await Library.AddFolderAndScanAsync(path);
    }

    public async Task RescanFolderAsync(FolderItem folder)
    {
        await Library.RescanFolderAsync(folder);
    }

    public void RemoveFolder(FolderItem folder)
    {
        Library.RemoveFolder(folder);
    }
}
