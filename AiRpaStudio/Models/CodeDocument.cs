using System;
using System.IO;
using System.Text;
using Agent.Mvvm;
using RPA.Helpers;
using RPA.Logging;

namespace RPA.Models
{
    /// <summary>
    /// Model for a code file opened in the studio code editor.
    /// </summary>
    public class CodeDocument : BaseModel
    {
        private string filePath;
        private string text;
        private string title;
        private bool isDirty;

        public string FilePath
        {
            get => filePath;
            private set
            {
                filePath = value;
                OnPropertyChanged();
            }
        }

        public string Text
        {
            get => text;
            set
            {
                if (string.Equals(text, value, StringComparison.Ordinal))
                {
                    return;
                }

                text = value;
                OnPropertyChanged();
                IsDirty = true;
            }
        }

        public bool IsDirty
        {
            get => isDirty;
            set
            {
                if (isDirty == value)
                {
                    return;
                }

                isDirty = value;
                OnPropertyChanged();
            }
        }

        public string Title => string.IsNullOrEmpty(title)
            ? (string.IsNullOrEmpty(filePath) ? "Untitled" : Path.GetFileName(filePath))
            : title;

        public string Language => CodeLanguageProvider.GetLanguageForExtension(filePath);

        /// <summary>Loads a code document from disk. The document starts in a clean state.</summary>
        public static CodeDocument Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Path is required.", nameof(path));
            }

            if (!File.Exists(path))
            {
                throw new FileNotFoundException("File not found.", path);
            }

            OpenDocumentTimer.Mark("CodeDocument.Load: File.ReadAllText");
            string content = File.ReadAllText(path);
            OpenDocumentTimer.Mark("CodeDocument.Load: файл прочитан");
            return new CodeDocument
            {
                filePath = path,
                text = content,
                title = Path.GetFileName(path),
                isDirty = false
            };
        }

        /// <summary>
        /// Создаёт документ из текста, уже находящегося в памяти (например, XAML, сериализованный из
        /// открытого дизайнера), не читая диск. Признак «изменён» переносится: так вкладка дизайнера,
        /// уже помеченная звёздочкой, сохраняет её при переключении в редактор кода.
        /// </summary>
        public static CodeDocument FromText(string path, string text, bool isDirty)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Path is required.", nameof(path));
            }

            return new CodeDocument
            {
                filePath = path,
                text = text ?? string.Empty,
                title = Path.GetFileName(path),
                isDirty = isDirty
            };
        }


        /// <summary>Saves the current text back to disk and clears the dirty flag.</summary>
        public void Save()
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new InvalidOperationException("File path is not set.");
            }

            File.WriteAllText(filePath, text, new UTF8Encoding(false));
            IsDirty = false;
        }
    }
}
