using iText.Kernel.Pdf;
using iText.Layout;
using iText.Layout.Element;
using System.Diagnostics;

public class CreateTestPdf
{
    public static void CreatePdf(string path)
    {
        try
        {
            Debug.WriteLine($"Attempting to create PDF at: {path}");

            // Ensure directory exists
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
                Debug.WriteLine($"Created directory: {directory}");
            }

            using (var writer = new PdfWriter(path))
            {
                Debug.WriteLine("PdfWriter created");

                using (var pdf = new PdfDocument(writer))
                {
                    Debug.WriteLine("PdfDocument created");

                    using (var document = new Document(pdf))
                    {
                        Debug.WriteLine("Document created, adding content...");

                        document.Add(new Paragraph("Sample PDF for OCR Testing"));
                        document.Add(new Paragraph("This is a sample PDF text content for OCR testing."));
                        document.Add(new Paragraph("Line 2 of the test content."));
                        document.Add(new Paragraph("Line 3 with some numbers: 12345"));
                        document.Add(new Paragraph("Testing OCR functionality with Tesseract."));
                        document.Add(new Paragraph("Japanese test: これはOCRテストです。"));

                        Debug.WriteLine("Content added successfully");
                    }

                    Debug.WriteLine("Document disposed");
                }

                Debug.WriteLine("PdfDocument disposed");
            }

            Debug.WriteLine("PdfWriter disposed, checking file...");

            if (File.Exists(path))
            {
                var size = new FileInfo(path).Length;
                Debug.WriteLine($"PDF created successfully: {size} bytes");
            }
            else
            {
                Debug.WriteLine("ERROR: PDF file does not exist after creation!");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"ERROR creating PDF: {ex.Message}");
            Debug.WriteLine($"Stack trace: {ex.StackTrace}");
            throw;
        }
    }
}