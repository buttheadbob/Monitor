using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace PreviewHost;

/// <summary>One folder of another provider's files.</summary>
internal sealed class PrefixedFiles(IFileProvider files, string folder) : IFileProvider
{
    public IFileInfo GetFileInfo(string subpath) => files.GetFileInfo(folder + "/" + subpath.TrimStart('/'));

    public IDirectoryContents GetDirectoryContents(string subpath) => files.GetDirectoryContents(folder + "/" + subpath.TrimStart('/'));

    public IChangeToken Watch(string filter) => files.Watch(folder + "/" + filter.TrimStart('/'));
}
