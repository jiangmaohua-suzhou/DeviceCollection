using ClosedXML.Excel;
using DeviceCollection.Models;
using Microsoft.Win32;

namespace DeviceCollection.Services;

/// <summary>
/// 历史数据导出 Excel 服务，使用 ClosedXML 生成 .xlsx 文件。
/// </summary>
public sealed class ExcelExportService
{
    /// <summary>
    /// 弹出保存对话框并将数据点列表导出为 Excel。
    /// </summary>
    public bool ExportToExcel(IEnumerable<DeviceDataPoint> dataPoints, string defaultFileName = "设备历史数据")
    {
        var dialog = new SaveFileDialog
        {
            Filter = "Excel 文件 (*.xlsx)|*.xlsx",
            FileName = $"{defaultFileName}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx",
            Title = "导出历史数据"
        };

        if (dialog.ShowDialog() != true)
            return false;

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("历史数据");

        // 表头
        sheet.Cell(1, 1).Value = "时间";
        sheet.Cell(1, 2).Value = "设备ID";
        sheet.Cell(1, 3).Value = "设备名称";
        sheet.Cell(1, 4).Value = "参数";
        sheet.Cell(1, 5).Value = "数值";
        sheet.Cell(1, 6).Value = "单位";
        sheet.Cell(1, 7).Value = "协议";

        var headerRange = sheet.Range(1, 1, 1, 7);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Fill.BackgroundColor = XLColor.LightSteelBlue;

        int row = 2;
        foreach (var p in dataPoints.OrderBy(x => x.Timestamp))
        {
            sheet.Cell(row, 1).Value = p.Timestamp.ToLocalTime();
            sheet.Cell(row, 2).Value = p.DeviceId;
            sheet.Cell(row, 3).Value = p.DeviceName;
            sheet.Cell(row, 4).Value = p.ParameterName;
            sheet.Cell(row, 5).Value = p.Value;
            sheet.Cell(row, 6).Value = p.Unit;
            sheet.Cell(row, 7).Value = p.Protocol.ToString();
            row++;
        }

        sheet.Columns().AdjustToContents();
        workbook.SaveAs(dialog.FileName);
        return true;
    }
}
