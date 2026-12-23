// using System.IO;
// using System.Threading;
// using System.Threading.Tasks;
//
//
// namespace MyBookShelf.Services;
//
// public sealed class BookExportService(Window owner) : IBookExportService
// {
//     public async Task SaveAsync(string sourcePath, string suggestedFileName, CancellationToken cancellationToken = default)
//     {
//         if (!File.Exists(sourcePath))
//             throw new FileNotFoundException("The cached EPUB is no longer available.", sourcePath);
//
//         IStorageFile? destination = await owner.StorageProvider.SaveFilePickerAsync(
//             new FilePickerSaveOptions
//             {
//                 Title = "Save EPUB",
//                 SuggestedFileName = suggestedFileName,
//                 FileTypeChoices =
//                 [
//                     new FilePickerFileType("EPUB publication")
//                     {
//                         Patterns = ["*.epub"],
//                     },
//                 ],
//             });
//         if (destination is null)
//             return;
//
//         await using FileStream source = File.OpenRead(sourcePath);
//         await using Stream output = await destination.OpenWriteAsync();
//         await source.CopyToAsync(output, cancellationToken);
//     }
// }
