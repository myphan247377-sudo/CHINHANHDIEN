using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using DienChiNhanh.Core.Contracts;
using DienChiNhanh.Core.Entities;
using DienChiNhanh.Data;
using DienChiNhanh.Data.Models;
using DienChiNhanh.Data.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DienChiNhanh.Tests;

public sealed class ContractExportTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public void GenerateDocxBytes_ProducesValidOpenXmlArchive_WithVietnameseContractContent()
    {
        var signedDate = new DateOnly(2026, 12, 12);
        var (eCode, sigHash) = ContractDocumentData.ComputeElectronicSignature(
            "2026/HD-PE01009901",
            "PE01009901",
            "Công ty TNHH Thành Công & Đối tác <A>",
            "CT-2026-9901",
            signedDate);

        var data = new ContractDocumentData(
            ContractId: 99,
            ContractNumber: "2026/HD-PE01009901",
            SignedDate: signedDate,
            StatusLabel: "Đang cấp điện",
            CustomerId: 99,
            CustomerCode: "PE01009901",
            CustomerFullName: "Công ty TNHH Thành Công & Đối tác <A>",
            CccdMst: "0109988776",
            Phone: "0912000111",
            Email: "thanhcong@example.com",
            ServiceAddress: "Số 10 & 12 Đường Cầu Giấy > Hà Nội",
            CustomerType: CustomerType.Business,
            HouseholdCount: 2,
            VoltageLevel: VoltageLevel.Low,
            MeterSerialNumber: "CT-2026-9901",
            StartYear: 2026,
            StartMonth: 12,
            InitialIndex: 150,
            DialDigits: 6,
            Multiplier: 1.0m,
            SealCode: "NC-9901",
            ReadingRouteCode: "TG-Q1-01",
            ReadingRouteName: "Tuyến Cầu Giấy 1",
            SubstationName: "TBA 110kV Cầu Giấy",
            LinkedUsername: "pe01009901",
            Purposes: [new ContractPurposeItem("KD_KHAC", "Kinh doanh dịch vụ khác", 100m)],
            ElectronicContractCode: eCode,
            DigitalSignatureHash: sigHash,
            SignedAtUtc: new DateTime(2026, 12, 12, 3, 0, 0, DateTimeKind.Utc));

        var bytes = ContractDocumentGenerator.GenerateDocxBytes(data);
        Assert.NotEmpty(bytes);

        using var ms = new MemoryStream(bytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);

        Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
        Assert.NotNull(zip.GetEntry("_rels/.rels"));
        Assert.NotNull(zip.GetEntry("word/_rels/document.xml.rels"));
        Assert.NotNull(zip.GetEntry("word/styles.xml"));
        var docEntry = zip.GetEntry("word/document.xml");
        Assert.NotNull(docEntry);

        using var reader = new StreamReader(docEntry!.Open());
        var documentXml = reader.ReadToEnd();
        var parsed = XDocument.Parse(documentXml);
        Assert.NotNull(parsed.Root);

        Assert.Contains("HỢP ĐỒNG MUA BÁN ĐIỆN", documentXml);
        Assert.Contains("2026/HD-PE01009901", documentXml);
        Assert.Contains("PE01009901", documentXml);
        Assert.Contains("CT-2026-9901", documentXml);
        Assert.Contains(eCode, documentXml);
        Assert.Contains(sigHash, documentXml);
        Assert.Contains("0346 902 527", documentXml);
        Assert.Contains("FBU Hà Nội-31-DVH", documentXml);
        Assert.Contains("Công ty TNHH Thành Công &amp; Đối tác &lt;A&gt;", documentXml);
    }

    [Fact]
    public void GenerateWordDocHtml_ElectronicHtml_And_ElectronicXml_AreValidAndComplete()
    {
        var signedDate = new DateOnly(2026, 12, 12);
        var (eCode, sigHash) = ContractDocumentData.ComputeElectronicSignature(
            "2026/HD-PE01009902",
            "PE01009902",
            "Lê Thị Hoa",
            "CT-2026-9902",
            signedDate);

        var data = new ContractDocumentData(
            ContractId: 100,
            ContractNumber: "2026/HD-PE01009902",
            SignedDate: signedDate,
            StatusLabel: "Đang cấp điện",
            CustomerId: 100,
            CustomerCode: "PE01009902",
            CustomerFullName: "Lê Thị Hoa",
            CccdMst: "001199001122",
            Phone: "0988777666",
            Email: "hoa.le@example.com",
            ServiceAddress: "125 Nguyễn Phong Sắc, Hà Nội",
            CustomerType: CustomerType.Household,
            HouseholdCount: 1,
            VoltageLevel: VoltageLevel.Low,
            MeterSerialNumber: "CT-2026-9902",
            StartYear: 2026,
            StartMonth: 12,
            InitialIndex: 0,
            DialDigits: 5,
            Multiplier: 1.0m,
            SealCode: "NC-9902",
            ReadingRouteCode: "TG-Q1-01",
            ReadingRouteName: "Tuyến 1",
            SubstationName: "TBA 1",
            LinkedUsername: "pe01009902",
            Purposes: [new ContractPurposeItem("SH", "Sinh hoạt bậc thang", 100m)],
            ElectronicContractCode: eCode,
            DigitalSignatureHash: sigHash,
            SignedAtUtc: new DateTime(2026, 12, 12, 3, 0, 0, DateTimeKind.Utc));

        var docHtml = ContractDocumentGenerator.GenerateWordDocHtml(data);
        Assert.Contains("urn:schemas-microsoft-com:office:word", docHtml);
        Assert.Contains("2026/HD-PE01009902", docHtml);
        Assert.Contains("Lê Thị Hoa", docHtml);

        var electronicHtml = ContractDocumentGenerator.GenerateElectronicHtml(data);
        Assert.Contains("<!DOCTYPE html>", electronicHtml);
        Assert.Contains("<svg", electronicHtml);
        Assert.Contains("0346 902 527", electronicHtml);
        Assert.Contains("FBU Hà Nội-31-DVH", electronicHtml);
        Assert.Contains(eCode, electronicHtml);
        Assert.Contains(sigHash, electronicHtml);

        var xml = ContractDocumentGenerator.GenerateElectronicXml(data);
        var xdoc = XDocument.Parse(xml);
        Assert.Equal("HopDongDienTu", xdoc.Root?.Name.LocalName);
        Assert.Equal("FBU Hà Nội-31-DVH", xdoc.Descendants("DiaChi").First().Value);
        Assert.Equal(eCode, xdoc.Descendants("MaHopDongDienTu").First().Value);
        Assert.Equal(sigHash, xdoc.Descendants("MaBamChuKy").First().Value);
    }

    [Fact]
    public async Task CreateNewCustomer_AutoCreatesContract_AndBuildsExportBundle()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        var customerService = new CustomerMeterService(scope.ContextFactory);
        var contractService = new ContractService(scope.ContextFactory);

        var created = await customerService.SaveAsync(new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01009950",
            FullName: "Trần Quốc Bảo",
            Address: "88 Xuân Thủy, Cầu Giấy, Hà Nội",
            MeterSerialNumber: "CT-2026-9950",
            StartYear: 2026,
            StartMonth: 12,
            InitialIndex: 120,
            CustomerType: CustomerType.Household,
            AccountUsername: "tranquocbao",
            AccountPassword: "User@2026",
            RequireCustomerAccount: true,
            CccdMst: "001090123456",
            Phone: "0912345999",
            Email: "bao.tran@example.com",
            HouseholdCount: 2));

        Assert.NotNull(created.ContractId);
        Assert.False(string.IsNullOrWhiteSpace(created.ContractNumber));
        Assert.Equal(2, created.HouseholdCount);
        Assert.Equal("001090123456", created.CccdMst);
        Assert.Equal("0912345999", created.Phone);
        Assert.Equal("bao.tran@example.com", created.Email);
        Assert.Equal("tranquocbao", created.LinkedUsername);

        await using (var db = await scope.ContextFactory.CreateDbContextAsync())
        {
            var contract = await db.ElectricityContracts
                .Include(c => c.Purposes)
                .FirstOrDefaultAsync(c => c.Id == created.ContractId!.Value);
            Assert.NotNull(contract);
            Assert.Equal(2, contract!.HouseholdCount);
            Assert.Equal(100m, contract.Purposes.Sum(p => p.Percentage));

            var meter = await db.Meters.FirstAsync(m => m.Id == created.MeterId);
            Assert.Equal(contract.Id, meter.ContractId);
        }

        var bundle = await contractService.GetContractDocumentAsync(created.CustomerId, created.ContractId);
        Assert.Equal("PE01009950", bundle.Document.CustomerCode);
        Assert.Equal("Trần Quốc Bảo", bundle.Document.CustomerFullName);
        Assert.Equal("001090123456", bundle.Document.CccdMst);
        Assert.Equal("0912345999", bundle.Document.Phone);
        Assert.Equal(2, bundle.Document.HouseholdCount);
        Assert.Equal("tranquocbao", bundle.Document.LinkedUsername);
        Assert.StartsWith("EHD-", bundle.Document.ElectronicContractCode);
        Assert.Equal(64, bundle.Document.DigitalSignatureHash.Length);
        Assert.Contains("PE01009950", bundle.ElectronicHtml);
        Assert.NotNull(XDocument.Parse(bundle.ElectronicXml).Root);
    }

    [Fact]
    public async Task ApiV1ContractExportEndpoints_ReturnDocxDocHtmlXml_AndEnforceCustomerIsolation()
    {
        await using var scope = await SqlServerTestScope.CreateInitializedAsync();
        await using var factory = CreateApiFactory(scope);

        using var clerkClient = factory.CreateClient();
        var clerkToken = await LoginAsync(clerkClient, "nvkd01", "123456");
        clerkClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", clerkToken);

        // Tạo khách hàng mới qua API /api/v1/customers (tự động lập hợp đồng)
        var createRes = await clerkClient.PostAsJsonAsync("/api/v1/customers", new SaveCustomerMeterRequest(
            CustomerId: null,
            MeterId: null,
            CustomerCode: "PE01009960",
            FullName: "Nguyễn Thị Lan Anh",
            Address: "12 Hoàng Quốc Việt, Hà Nội",
            MeterSerialNumber: "CT-2026-9960",
            StartYear: 2026,
            StartMonth: 12,
            InitialIndex: 0,
            CustomerType: CustomerType.Household,
            AccountUsername: "lananh9960",
            AccountPassword: "User@2026",
            RequireCustomerAccount: true,
            CccdMst: "001195009960",
            Phone: "0977888960",
            Email: "lananh@example.com",
            HouseholdCount: 1), JsonOptions);

        Assert.Equal(HttpStatusCode.OK, createRes.StatusCode);
        var created = await createRes.Content.ReadFromJsonAsync<CustomerMeterDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.NotNull(created!.ContractId);

        // 1. Nhân viên tải JSON bundle, .docx, .doc, .html, .xml
        var docBundleRes = await clerkClient.GetAsync($"/api/v1/contracts/{created.CustomerId}/document");
        Assert.Equal(HttpStatusCode.OK, docBundleRes.StatusCode);
        var bundle = await docBundleRes.Content.ReadFromJsonAsync<ContractDocumentBundleDto>(JsonOptions);
        Assert.NotNull(bundle);
        Assert.Equal(created.ContractNumber, bundle!.Document.ContractNumber);

        var docxRes = await clerkClient.GetAsync($"/api/v1/contracts/{created.CustomerId}/docx");
        Assert.Equal(HttpStatusCode.OK, docxRes.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", docxRes.Content.Headers.ContentType?.MediaType);
        var docxBytes = await docxRes.Content.ReadAsByteArrayAsync();
        using (var zip = new ZipArchive(new MemoryStream(docxBytes), ZipArchiveMode.Read))
        {
            Assert.NotNull(zip.GetEntry("word/document.xml"));
        }

        var docRes = await clerkClient.GetAsync($"/api/v1/contracts/{created.CustomerId}/doc");
        Assert.Equal(HttpStatusCode.OK, docRes.StatusCode);
        Assert.Equal("application/msword", docRes.Content.Headers.ContentType?.MediaType);

        var htmlRes = await clerkClient.GetAsync($"/api/v1/contracts/{created.CustomerId}/electronic-html");
        Assert.Equal(HttpStatusCode.OK, htmlRes.StatusCode);
        Assert.Equal("text/html", htmlRes.Content.Headers.ContentType?.MediaType);
        var html = await htmlRes.Content.ReadAsStringAsync();
        Assert.Contains(bundle.Document.ElectronicContractCode, html);

        var xmlRes = await clerkClient.GetAsync($"/api/v1/contracts/{created.CustomerId}/electronic-xml");
        Assert.Equal(HttpStatusCode.OK, xmlRes.StatusCode);
        Assert.Equal("application/xml", xmlRes.Content.Headers.ContentType?.MediaType);
        var xmlText = await xmlRes.Content.ReadAsStringAsync();
        Assert.Equal("HopDongDienTu", XDocument.Parse(xmlText).Root?.Name.LocalName);

        // 2. Khách hàng mới xem/tải được hợp đồng của chính mình, bị chặn 403 khi truy cập hộ khác
        using var customerClient = factory.CreateClient();
        var customerToken = await LoginAsync(customerClient, "lananh9960", "User@2026");
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);

        Assert.Equal(HttpStatusCode.OK, (await customerClient.GetAsync($"/api/v1/contracts/{created.CustomerId}/docx")).StatusCode);

        await using var db = await scope.ContextFactory.CreateDbContextAsync();
        var otherCustomerId = await db.Customers
            .Where(c => c.Id != created.CustomerId)
            .Select(c => c.Id)
            .FirstAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await customerClient.GetAsync($"/api/v1/contracts/{otherCustomerId}/document")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customerClient.GetAsync($"/api/v1/contracts/{otherCustomerId}/docx")).StatusCode);
    }

    private static WebApplicationFactory<Program> CreateApiFactory(SqlServerTestScope scope)
    {
        var dynamicFactory = (DynamicAppDbContextFactory)scope.ContextFactory;
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DynamicAppDbContextFactory>();
                services.RemoveAll<IDbContextFactory<AppDbContext>>();
                services.AddSingleton(dynamicFactory);
                services.AddSingleton<IDbContextFactory<AppDbContext>>(dynamicFactory);
            });
        });
    }

    private static async Task<string> LoginAsync(HttpClient client, string username, string password)
    {
        var res = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var payload = await res.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        return payload.GetProperty("token").GetString()!;
    }
}
