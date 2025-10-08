using UglyToad.PdfPig;
using System.Diagnostics;
using Tesseract;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Xobject;
using SkiaSharp;

namespace MauiMacApp;

public partial class MainPage : ContentPage
{
	int count = 0;

	public MainPage()
	{
		InitializeComponent();
	}

	private void OnCounterClicked(object? sender, EventArgs e)
	{
		count++;

		if (count == 1)
			CounterBtn.Text = $"Clicked {count} time";
		else
			CounterBtn.Text = $"Clicked {count} times";

		SemanticScreenReader.Announce(CounterBtn.Text);
	}

	private async void OnFilePickerClicked(object? sender, EventArgs e)
	{
		try
		{
			var customFileType = new FilePickerFileType(
				new Dictionary<DevicePlatform, IEnumerable<string>>
				{
					{ DevicePlatform.iOS, new[] { "com.adobe.pdf" } },
					{ DevicePlatform.Android, new[] { "application/pdf" } },
					{ DevicePlatform.WinUI, new[] { ".pdf" } },
					{ DevicePlatform.Tizen, new[] { "*/*" } },
					{ DevicePlatform.macOS, new[] { "pdf" } },
					{ DevicePlatform.MacCatalyst, new[] { "com.adobe.pdf" } }
				});

			var options = new PickOptions
			{
				PickerTitle = "PDFファイルを選択してください",
				FileTypes = customFileType
			};

			var result = await FilePicker.Default.PickAsync(options);

			if (result != null)
			{
				SelectedFileLabel.Text = $"選択されたファイル: {result.FileName}";

				var filePath = result.FullPath;

				using (UglyToad.PdfPig.PdfDocument document = UglyToad.PdfPig.PdfDocument.Open(filePath))
				{
					Debug.WriteLine($"========== PDF情報 ==========");
					Debug.WriteLine($"ファイル名: {result.FileName}");
					Debug.WriteLine($"ページ数: {document.NumberOfPages}");
					Debug.WriteLine($"========== テキスト内容 ==========");

					foreach (var page in document.GetPages())
					{
						Debug.WriteLine($"\n--- ページ {page.Number} ---");
						string pageText = page.Text;
						Debug.WriteLine(pageText);
					}

					Debug.WriteLine($"========== 抽出完了 ==========");
				}

				await DisplayAlert("ファイル選択", $"PDFのテキストがデバッグコンソールに出力されました:\n{result.FileName}", "OK");
			}
			else
			{
				SelectedFileLabel.Text = "ファイルが選択されませんでした";
			}
		}
		catch (Exception ex)
		{
			Debug.WriteLine($"エラー: {ex.Message}");
			await DisplayAlert("エラー", $"ファイル選択中にエラーが発生しました: {ex.Message}", "OK");
		}
	}

	private async void OnOcrClicked(object? sender, EventArgs e)
	{
		try
		{
			OcrResultLabel.Text = "OCR処理中...";

			// Use app-specific directories that the app has permission to access
			string pdfDirectory = Path.Combine(FileSystem.AppDataDirectory, "pdf");
			string testPdfPath = Path.Combine(pdfDirectory, "テストデータ.pdf");
			string tessdataPath = Path.Combine(FileSystem.AppDataDirectory, "tessdata");

			Debug.WriteLine($"PDF Directory: {pdfDirectory}");
			Debug.WriteLine($"Test PDF Path: {testPdfPath}");
			Debug.WriteLine($"Tessdata Directory: {tessdataPath}");

			// Ensure directories exist
			Directory.CreateDirectory(pdfDirectory);
			Directory.CreateDirectory(tessdataPath);

			// Copy tessdata files from resources if they don't exist
			await CopyTessdataIfNeeded(tessdataPath);

			// Copy PDF from app bundle if it doesn't exist in AppDataDirectory
			if (!File.Exists(testPdfPath))
			{
				try
				{
					Debug.WriteLine($"Copying PDF from app bundle to: {testPdfPath}");
					using (var stream = await FileSystem.OpenAppPackageFileAsync("pdf/テストデータ.pdf"))
					{
						if (stream != null)
						{
							using (var fileStream = File.Create(testPdfPath))
							{
								await stream.CopyToAsync(fileStream);
							}
							Debug.WriteLine($"PDF copied successfully ({new FileInfo(testPdfPath).Length} bytes)");
						}
						else
						{
							await DisplayAlert("警告", "アプリバンドルにPDFファイルが見つかりません。pdf/テストデータ.pdfをMauiAssetとして追加してください。", "OK");
							OcrResultLabel.Text = "PDFファイルが見つかりません";
							return;
						}
					}
				}
				catch (Exception copyEx)
				{
					Debug.WriteLine($"Failed to copy PDF: {copyEx.Message}");
					await DisplayAlert("警告", $"PDFファイルのコピーに失敗しました: {copyEx.Message}\n\npdf/テストデータ.pdfをMauiAssetとして追加してください。", "OK");
					OcrResultLabel.Text = "PDFファイルのコピーに失敗";
					return;
				}
			}

			// Get all PDF files in the directory
			var pdfFiles = Directory.GetFiles(pdfDirectory, "*.pdf");
			var txtFiles = Directory.GetFiles(pdfDirectory, "*.txt"); // For testing

			if (pdfFiles.Length == 0 && txtFiles.Length == 0)
			{
				await DisplayAlert("情報", "PDFディレクトリにファイルが見つかりません", "OK");
				OcrResultLabel.Text = "ファイルが見つかりません";
				return;
			}

			string ocrResults = "";

			// Process PDF files
			foreach (var pdfFile in pdfFiles)
			{
				string fileName = Path.GetFileName(pdfFile);
				ocrResults += $"\n=== {fileName} ===\n";

				try
				{
					// Verify file exists and has content
					var fileInfo = new FileInfo(pdfFile);
					Debug.WriteLine($"Processing: {fileName} ({fileInfo.Length} bytes)");

					if (fileInfo.Length == 0)
					{
						ocrResults += "エラー: PDFファイルが空です\n";
						continue;
					}

					// Extract text from PDF with fallback to PdfPig
					bool textExtracted = false;
					string errorMessage = "";

					// Try iText7 first
					try
					{
						using (PdfReader reader = new PdfReader(pdfFile))
						{
							reader.SetUnethicalReading(true); // Handle corrupted PDFs
							using (iText.Kernel.Pdf.PdfDocument pdfDoc = new iText.Kernel.Pdf.PdfDocument(reader))
							{
								for (int i = 1; i <= pdfDoc.GetNumberOfPages(); i++)
								{
									var page = pdfDoc.GetPage(i);
									var strategy = new SimpleTextExtractionStrategy();
									string pageText = PdfTextExtractor.GetTextFromPage(page, strategy);

									if (!string.IsNullOrWhiteSpace(pageText))
									{
										ocrResults += $"\nPage {i}:\n{pageText}\n";
										textExtracted = true;
									}
								}
							}
						}
					}
					catch (Exception iTextEx)
					{
						errorMessage = iTextEx.Message;
						Debug.WriteLine($"iText7 failed for {fileName}: {iTextEx.Message}");
					}

					// Fallback to PdfPig if iText7 failed
					if (!textExtracted)
					{
						try
						{
							using (UglyToad.PdfPig.PdfDocument pdfPigDoc = UglyToad.PdfPig.PdfDocument.Open(pdfFile))
							{
								foreach (var page in pdfPigDoc.GetPages())
								{
									string pageText = page.Text;
									if (!string.IsNullOrWhiteSpace(pageText))
									{
										ocrResults += $"\nPage {page.Number}:\n{pageText}\n";
										textExtracted = true;
									}
								}
							}
						}
						catch (Exception pigEx)
						{
							Debug.WriteLine($"PdfPig also failed for {fileName}: {pigEx.Message}");
							ocrResults += $"PDF読み込みエラー (iText7): {errorMessage}\n";
							ocrResults += $"代替方法も失敗 (PdfPig): {pigEx.Message}\n";
						}
					}

					// If still no text, try OCR
					if (!textExtracted)
					{
						ocrResults += "テキスト抽出失敗 - OCR実行中...\n";
						try
						{
							// Try to get page count using PdfPig for OCR
							using (UglyToad.PdfPig.PdfDocument pdfPigDoc = UglyToad.PdfPig.PdfDocument.Open(pdfFile))
							{
								for (int i = 1; i <= pdfPigDoc.NumberOfPages; i++)
								{
									ocrResults += $"\nPage {i}: (画像ベースPDF - Tesseract OCR実行中)\n";
									try
									{
										string ocrText = await PerformOcrOnPdfPage(pdfFile, i, tessdataPath);
										if (!string.IsNullOrWhiteSpace(ocrText))
										{
											ocrResults += $"OCR結果:\n{ocrText}\n";
										}
										else
										{
											ocrResults += "OCRでもテキストを抽出できませんでした\n";
										}
									}
									catch (Exception ocrEx)
									{
										ocrResults += $"OCRエラー: {ocrEx.Message}\n";
										Debug.WriteLine($"OCR Error: {ocrEx}");
									}
								}
							}
						}
						catch (Exception ocrPageEx)
						{
							ocrResults += $"OCR処理開始できませんでした: {ocrPageEx.Message}\n";
							Debug.WriteLine($"OCR page enumeration error: {ocrPageEx}");
						}
					}
				}
				catch (Exception ex)
				{
					ocrResults += $"予期しないエラー: {ex.Message}\n";
					Debug.WriteLine($"PDF処理エラー ({fileName}): {ex.Message}");
				}
			}

			// Process text files for testing
			foreach (var txtFile in txtFiles)
			{
				string fileName = Path.GetFileName(txtFile);
				ocrResults += $"\n=== {fileName} (テスト用) ===\n";

				try
				{
					string content = await File.ReadAllTextAsync(txtFile);
					ocrResults += content + "\n";
				}
				catch (Exception ex)
				{
					ocrResults += $"エラー: {ex.Message}\n";
				}
			}

			if (string.IsNullOrWhiteSpace(ocrResults))
			{
				ocrResults = "OCR結果: テキストが抽出できませんでした";
			}

			Debug.WriteLine($"========== OCR結果 ==========");
			Debug.WriteLine(ocrResults);
			Debug.WriteLine($"========== OCR完了 ==========");

			OcrResultLabel.Text = ocrResults;

			await DisplayAlert("完了", "OCR処理が完了しました", "OK");
		}
		catch (Exception ex)
		{
			Debug.WriteLine($"OCRエラー: {ex.Message}");
			await DisplayAlert("エラー", $"OCR処理中にエラーが発生しました: {ex.Message}", "OK");
			OcrResultLabel.Text = $"エラー: {ex.Message}";
		}
	}

	private async Task<string> PerformOcrOnPdfPage(string pdfPath, int pageNumber, string tessdataPath)
	{
		return await Task.Run(() =>
		{
			try
			{
				if (!Directory.Exists(tessdataPath))
				{
					Debug.WriteLine($"Tessdata directory not found: {tessdataPath}");
					return "Tesseractデータファイルが見つかりません";
				}

				// Convert PDF page to image and perform OCR
			using (var pdfDoc = UglyToad.PdfPig.PdfDocument.Open(pdfPath))
			{
				var page = pdfDoc.GetPage(pageNumber);

				// Try to extract text directly first
				string directText = page.Text;
				if (!string.IsNullOrWhiteSpace(directText))
				{
					return directText;
				}

				// If no text, try Tesseract OCR on embedded images
				var images = page.GetImages();
				string ocrResult = "";

				if (images.Any())
				{
					Debug.WriteLine($"Found {images.Count()} images on page {pageNumber}");

					// Initialize Tesseract
					using (var engine = new TesseractEngine(tessdataPath, "jpn+eng", EngineMode.Default))
					{
						foreach (var image in images)
						{
							try
							{
								var imageBytes = image.RawBytes.ToArray();
								if (imageBytes.Length > 0)
								{
									using (var ms = new MemoryStream(imageBytes))
									{
										// Try to create bitmap from image data using SkiaSharp
										try
										{
											using (var skBitmap = SKBitmap.Decode(ms))
											{
												if (skBitmap != null)
												{
													// Convert SkiaSharp bitmap to Tesseract Pix
													using (var pixData = skBitmap.Encode(SKEncodedImageFormat.Png, 100))
													{
														var pixBytes = pixData.ToArray();
														using (var pix = Pix.LoadFromMemory(pixBytes))
														using (var page2 = engine.Process(pix))
														{
															string text = page2.GetText();
															if (!string.IsNullOrWhiteSpace(text))
															{
																ocrResult += text + "\n";
															}
														}
													}
												}
											}
										}
										catch (Exception decodeEx)
										{
											// Image format might not be directly supported
											Debug.WriteLine($"Could not process image directly: {decodeEx.Message}");
										}
									}
								}
							}
							catch (Exception imgEx)
							{
								Debug.WriteLine($"Error processing image: {imgEx.Message}");
							}
						}
					}
				}
				else
				{
					Debug.WriteLine($"No images found on page {pageNumber}");
					return "ページに画像が見つかりません";
				}

				return ocrResult;
			}
			}
			catch (Exception ex)
			{
				Debug.WriteLine($"OCR Error: {ex}");
				return $"OCRエラー: {ex.Message}";
			}
		});
	}

	private async Task CopyTessdataIfNeeded(string targetPath)
	{
		try
		{
			// Check if tessdata files already exist
			var jpnFile = Path.Combine(targetPath, "jpn.traineddata");
			var engFile = Path.Combine(targetPath, "eng.traineddata");

			if (File.Exists(jpnFile) && File.Exists(engFile))
			{
				Debug.WriteLine("Tessdata files already exist");
				return;
			}

			Debug.WriteLine("Copying tessdata files from app bundle...");

			// Copy from MauiAsset
			var tessdataFiles = new[] { "eng.traineddata", "jpn.traineddata" };

			foreach (var fileName in tessdataFiles)
			{
				var targetFile = Path.Combine(targetPath, fileName);

				if (!File.Exists(targetFile))
				{
					try
					{
						// Open from app bundle asset
						using (var stream = await FileSystem.OpenAppPackageFileAsync($"tessdata/{fileName}"))
						{
							if (stream != null)
							{
								using (var fileStream = File.Create(targetFile))
								{
									await stream.CopyToAsync(fileStream);
								}
								Debug.WriteLine($"Copied {fileName} to {targetFile} ({new FileInfo(targetFile).Length} bytes)");
							}
						}
					}
					catch (Exception fileEx)
					{
						Debug.WriteLine($"Failed to copy {fileName}: {fileEx.Message}");
					}
				}
			}
		}
		catch (Exception ex)
		{
			Debug.WriteLine($"Failed to copy tessdata: {ex.Message}");
			Debug.WriteLine($"Stack trace: {ex.StackTrace}");
		}
	}
}
