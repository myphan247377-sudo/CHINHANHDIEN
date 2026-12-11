using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using DienChiNhanh.Core.Contracts;
using DienChiNhanh.Desktop.Printing;

namespace DienChiNhanh.Desktop.Views;

public partial class ContractPrintPreviewWindow : Window
{
    private readonly ContractDocumentData _contract;

    public ContractPrintPreviewWindow(ContractDocumentData contract)
    {
        InitializeComponent();
        _contract = contract;
        DocumentViewer.Document = ContractDocumentBuilder.BuildA4Document(contract);
    }

    private void OnPrintClick(object sender, RoutedEventArgs e)
    {
        var printDialog = new PrintDialog();
        if (printDialog.ShowDialog() != true)
        {
            return;
        }

        var printDoc = ContractDocumentBuilder.BuildA4Document(_contract);
        printDoc.PageWidth = printDialog.PrintableAreaWidth;
        printDoc.PageHeight = printDialog.PrintableAreaHeight;
        printDoc.ColumnWidth = printDialog.PrintableAreaWidth;

        var paginator = ((IDocumentPaginatorSource)printDoc).DocumentPaginator;
        var safeContractNo = _contract.ContractNumber.Replace('/', '-').Replace('\\', '-');
        printDialog.PrintDocument(paginator, $"HopDongDien-{safeContractNo}");
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
