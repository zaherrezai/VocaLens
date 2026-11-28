//using Microsoft.Windows.AI.Imaging;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Input;
using Tesseract;
using System.Collections.ObjectModel;
namespace VocaLens.ViewModels
{
    internal class ScannerViewModel : BaseViewModel
    {
        public ICommand SelectImageCommand { get; }
        public ObservableCollection<string> Words { get; }
        = new ObservableCollection<string>();
        private String extractedText = String.Empty;
        public String ExtractedText
        {
            get => extractedText;
            set
            {
                extractedText = value;
                OnPropertyChanged(nameof(ExtractedText));
            }
        }
        private ImageSource? _selectedImage;
        public ImageSource? selectedImage
        {
            get
            {
                return _selectedImage;
            }
            set
            {
                _selectedImage = value;
                OnPropertyChanged(nameof(selectedImage));
            }
        }
        public ScannerViewModel()
        {
            SelectImageCommand = new RelayCommand(SelectImage);
        }
        public async Task SelectImage()
        {
            FileResult? file = await FilePicker.Default.PickAsync();
            if (file == null)
            {
                return;
            }
            selectedImage = ImageSource.FromFile(file.FullPath);
            string tessdataPath = Path.Combine(
                FileSystem.AppDataDirectory,
                "tessdata"
            );
            Directory.CreateDirectory(tessdataPath);
            using var sourceStream = await FileSystem.OpenAppPackageFileAsync(
                "tessdata/deu.traineddata"
            );
            string filePath = Path.Combine(tessdataPath, "deu.traineddata");
            using (var destinationStream = File.Create(filePath))
            {
                await sourceStream.CopyToAsync(destinationStream);
            }
            using var engine = new TesseractEngine(tessdataPath,
                                                    "deu",
                                                     EngineMode.Default);
            using var img = Pix.LoadFromFile(file.FullPath);
            using var page = engine.Process(img);
            ExtractedText = page.GetText();

            string[] words = Regex.Matches(ExtractedText, @"\p{L}+")
                .Select(match => match.Value)
                .ToArray();

            Words.Clear();

            foreach (string word in words)
            {
                Words.Add(word);
            }
        }
    }
}
