using Elmahata.Application.Finance;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Common;

internal static class ShippingReportFile
{
    public static FileContentResult Render(ControllerBase controller, IFinanceReportFiles files, FinanceReportDocument document, string format)
    {
        if (format == "xlsx")
        {
            return controller.File(files.Excel(document),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", document.Name + ".xlsx");
        }

        if (format == "print")
        {
            controller.Response.Headers.ContentDisposition = "inline";
            return controller.File(files.Pdf(document), "application/pdf");
        }

        return controller.File(files.Pdf(document), "application/pdf", document.Name + ".pdf");
    }
}
