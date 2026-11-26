using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.IO;
using System.Linq;

namespace BoardlyApp.Services
{
    public class PdfReportService
    {
        public void GenerateTestReportPdf(string boardName, List<TestItem> items, string outputPdfPath)
        {
            if (items == null || items.Count == 0) return;

            string? tempDir = Path.GetDirectoryName(outputPdfPath);
            if (!string.IsNullOrEmpty(tempDir) && !Directory.Exists(tempDir))
            {
                Directory.CreateDirectory(tempDir);
            }

            int itemIndex = 0;
            int pageNumber = 1;

            int passedCount = items.Count(i => string.Equals(i.Status, "PASS", StringComparison.OrdinalIgnoreCase));
            int failedCount = items.Count(i => string.Equals(i.Status, "FAIL", StringComparison.OrdinalIgnoreCase));
            int pendingCount = items.Count(i => !string.Equals(i.Status, "PASS", StringComparison.OrdinalIgnoreCase) && !string.Equals(i.Status, "FAIL", StringComparison.OrdinalIgnoreCase));
            string overallStatus = failedCount > 0 ? "FAILED" : (pendingCount > 0 ? "INCOMPLETE" : "PASSED");

            using (var printDoc = new PrintDocument())
            {
                printDoc.PrinterSettings.PrinterName = "Microsoft Print to PDF";
                printDoc.PrinterSettings.PrintToFile = true;
                printDoc.PrinterSettings.PrintFileName = outputPdfPath;
                printDoc.PrintController = new StandardPrintController(); // Silent printing without Windows dialog

                printDoc.DefaultPageSettings.Margins = new Margins(40, 40, 40, 40);
                printDoc.DefaultPageSettings.PaperSize = new PaperSize("A4", 827, 1169); // A4 portrait

                printDoc.PrintPage += (sender, e) =>
                {
                    Graphics g = e.Graphics!;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                    Rectangle pageBounds = e.MarginBounds;
                    float startX = pageBounds.Left;
                    float startY = pageBounds.Top;
                    float contentWidth = pageBounds.Width;
                    float currentY = startY;

                    // Page 1: Board-Specific Heading & Metadata Box
                    if (pageNumber == 1)
                    {
                        // Heading: "<BoardName> Test Report"
                        using (var titleFont = new Font("Segoe UI", 16, FontStyle.Bold))
                        using (var titleBrush = new SolidBrush(Color.FromArgb(15, 15, 15)))
                        {
                            g.DrawString($"{boardName} Test Report", titleFont, titleBrush, startX, currentY);
                            currentY += 28;
                        }

                        using (var linePen = new Pen(Color.FromArgb(30, 30, 30), 1.5f))
                        {
                            g.DrawLine(linePen, startX, currentY, startX + contentWidth, currentY);
                        }
                        currentY += 12;

                        float metaBoxHeight = 52;
                        using (var metaBrush = new SolidBrush(Color.FromArgb(250, 250, 250)))
                        using (var borderPen = new Pen(Color.FromArgb(210, 210, 210), 1))
                        {
                            g.FillRectangle(metaBrush, startX, currentY, contentWidth, metaBoxHeight);
                            g.DrawRectangle(borderPen, startX, currentY, contentWidth, metaBoxHeight);
                        }

                        using (var boldFont = new Font("Segoe UI", 9.5F, FontStyle.Bold))
                        using (var regFont = new Font("Segoe UI", 9.5F, FontStyle.Regular))
                        using (var textBrush = new SolidBrush(Color.FromArgb(20, 20, 20)))
                        {
                            // Left Column: Board Name & Execution Date
                            g.DrawString("Board Name:", boldFont, textBrush, startX + 12, currentY + 8);
                            g.DrawString(boardName, regFont, textBrush, startX + 120, currentY + 8);

                            g.DrawString("Execution Date:", boldFont, textBrush, startX + 12, currentY + 28);
                            g.DrawString(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), regFont, textBrush, startX + 120, currentY + 28);

                            // Right Column: Summary & Overall Status (Normal clean text - no colored box)
                            float rightColX = startX + contentWidth - 300;
                            g.DrawString("Test Summary:", boldFont, textBrush, rightColX, currentY + 8);
                            g.DrawString($"{passedCount} Passed, {failedCount} Failed", regFont, textBrush, rightColX + 95, currentY + 8);

                            g.DrawString("Overall Status:", boldFont, textBrush, rightColX, currentY + 28);
                            g.DrawString(overallStatus, regFont, textBrush, rightColX + 95, currentY + 28);
                        }

                        currentY += metaBoxHeight + 12;
                    }
                    else
                    {
                        using (var contFont = new Font("Segoe UI", 10, FontStyle.Italic))
                        using (var brush = new SolidBrush(Color.FromArgb(80, 80, 80)))
                        {
                            g.DrawString($"{boardName} Test Report (Continued - Page {pageNumber})", contFont, brush, startX, currentY);
                        }
                        currentY += 20;
                    }

                    // Table Column Widths - Adjusted with 175px for Connector ID so long IDs never wrap!
                    float colWidthConn = 175;
                    float colWidthName = 230;
                    float colWidthExp = 105;
                    float colWidthMeas = 135;
                    float colWidthStatus = contentWidth - (colWidthConn + colWidthName + colWidthExp + colWidthMeas); // ~102px

                    // Table Header - Clean Solid Black Bar
                    float headerHeight = 26;
                    using (var headerBrush = new SolidBrush(Color.FromArgb(25, 25, 25)))
                    {
                        g.FillRectangle(headerBrush, startX, currentY, contentWidth, headerHeight);
                    }

                    using (var thFont = new Font("Segoe UI", 9, FontStyle.Bold))
                    using (var whiteBrush = new SolidBrush(Color.White))
                    {
                        StringFormat leftSf = new StringFormat 
                        { 
                            LineAlignment = StringAlignment.Center,
                            FormatFlags = StringFormatFlags.NoWrap
                        };
                        StringFormat centerSf = new StringFormat 
                        { 
                            Alignment = StringAlignment.Center, 
                            LineAlignment = StringAlignment.Center,
                            FormatFlags = StringFormatFlags.NoWrap
                        };

                        g.DrawString("Connector ID", thFont, whiteBrush, new RectangleF(startX + 8, currentY, colWidthConn - 8, headerHeight), leftSf);
                        g.DrawString("Test Name", thFont, whiteBrush, new RectangleF(startX + colWidthConn + 8, currentY, colWidthName - 8, headerHeight), leftSf);
                        g.DrawString("Expected Value", thFont, whiteBrush, new RectangleF(startX + colWidthConn + colWidthName + 8, currentY, colWidthExp - 8, headerHeight), leftSf);
                        g.DrawString("Measured Value", thFont, whiteBrush, new RectangleF(startX + colWidthConn + colWidthName + colWidthExp + 8, currentY, colWidthMeas - 8, headerHeight), leftSf);
                        g.DrawString("Status", thFont, whiteBrush, new RectangleF(startX + colWidthConn + colWidthName + colWidthExp + colWidthMeas, currentY, colWidthStatus, headerHeight), centerSf);
                    }

                    currentY += headerHeight;

                    // Table Rows
                    float rowHeight = 24;
                    using (var rowFont = new Font("Segoe UI", 8.5F, FontStyle.Regular))
                    using (var statusFont = new Font("Segoe UI", 8.5F, FontStyle.Bold))
                    using (var textBrush = new SolidBrush(Color.FromArgb(20, 20, 20)))
                    using (var passBrush = new SolidBrush(Color.FromArgb(40, 167, 69)))
                    using (var failBrush = new SolidBrush(Color.FromArgb(220, 53, 69)))
                    using (var pendBrush = new SolidBrush(Color.FromArgb(100, 100, 100)))
                    using (var altBgBrush = new SolidBrush(Color.FromArgb(248, 248, 248)))
                    using (var borderPen = new Pen(Color.FromArgb(220, 220, 220), 1))
                    {
                        // Strict NoWrap format: prevents text from wrapping onto next line or colliding with rows!
                        StringFormat leftSf = new StringFormat 
                        { 
                            LineAlignment = StringAlignment.Center, 
                            Trimming = StringTrimming.EllipsisCharacter,
                            FormatFlags = StringFormatFlags.NoWrap 
                        };
                        StringFormat centerSf = new StringFormat 
                        { 
                            Alignment = StringAlignment.Center, 
                            LineAlignment = StringAlignment.Center,
                            FormatFlags = StringFormatFlags.NoWrap 
                        };

                        float maxTableY = pageBounds.Bottom - 95; // Room for "Verified By" with generous breathing room at bottom

                        while (itemIndex < items.Count)
                        {
                            if (currentY + rowHeight > maxTableY)
                            {
                                // Multi-page break
                                e.HasMorePages = true;
                                pageNumber++;
                                return;
                            }

                            var item = items[itemIndex];
                            bool isAlt = (itemIndex % 2 == 1);
                            if (isAlt)
                            {
                                g.FillRectangle(altBgBrush, startX, currentY, contentWidth, rowHeight);
                            }

                            // Horizontal separator line
                            g.DrawLine(borderPen, startX, currentY + rowHeight, startX + contentWidth, currentY + rowHeight);

                            string cleanConn = (item.ConnectorId ?? "").Replace("→", "->");
                            g.DrawString(cleanConn, rowFont, textBrush, new RectangleF(startX + 8, currentY, colWidthConn - 10, rowHeight), leftSf);
                            g.DrawString(item.TestName ?? "", rowFont, textBrush, new RectangleF(startX + colWidthConn + 8, currentY, colWidthName - 10, rowHeight), leftSf);
                            g.DrawString(item.ExpectedValue ?? "", rowFont, textBrush, new RectangleF(startX + colWidthConn + colWidthName + 8, currentY, colWidthExp - 10, rowHeight), leftSf);
                            g.DrawString(item.MeasuredValue ?? "", rowFont, textBrush, new RectangleF(startX + colWidthConn + colWidthName + colWidthExp + 8, currentY, colWidthMeas - 10, rowHeight), leftSf);

                            // Status cell
                            Brush stBrush = string.Equals(item.Status, "PASS", StringComparison.OrdinalIgnoreCase) ? passBrush :
                                            string.Equals(item.Status, "FAIL", StringComparison.OrdinalIgnoreCase) ? failBrush : pendBrush;

                            g.DrawString(item.Status ?? "PENDING", statusFont, stBrush, new RectangleF(startX + colWidthConn + colWidthName + colWidthExp + colWidthMeas, currentY, colWidthStatus, rowHeight), centerSf);

                            currentY += rowHeight;
                            itemIndex++;
                        }
                    }

                    // Bottom: "Verified By" Section with generous spacing above (only drawn on last page, no other footer text)
                    currentY += 60;
                    using (var verifiedFont = new Font("Segoe UI", 11, FontStyle.Bold))
                    using (var verifiedBrush = new SolidBrush(Color.FromArgb(15, 15, 15)))
                    {
                        g.DrawString("Verified By: ____________________________________________________", verifiedFont, verifiedBrush, startX + 10, currentY);
                    }

                    e.HasMorePages = false;
                };

                printDoc.Print();
            }
        }
    }
}
