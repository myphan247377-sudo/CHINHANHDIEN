namespace DienChiNhanh.Api;

/// <summary>
/// Cổng tự phục vụ khách hàng điện lực trực tuyến (GET /portal).
/// Hỗ trợ tra cứu hóa đơn, biểu đồ sản lượng 12 tháng, tải XML/A4, thanh toán VietQR,
/// ước tính bậc thang 2892/QĐ-BCT và gửi yêu cầu / khiếu nại trực tuyến.
/// </summary>
internal static class PortalHtml
{
    public static string Render() => """
<!DOCTYPE html>
<html lang="vi">
<head>
  <meta charset="UTF-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0" />
  <title>Cổng Khách Hàng – Electricity bill ProMax</title>
  <style>
    :root {
      --evn-blue: #0B3D91;
      --evn-blue-dark: #072A66;
      --evn-amber: #D97706;
      --evn-emerald: #0F766E;
      --evn-red: #B91C1C;
      --bg: #F8FAFC;
      --card: #FFFFFF;
      --border: #CBD5E1;
      --text: #0F172A;
      --muted: #475569;
      --ok-bg: #ECFDF5;
      --ok-text: #0F766E;
      --warn-bg: #FFFBEB;
      --warn-text: #B45309;
      --err-bg: #FEF2F2;
      --err-text: #B91C1C;
    }
    * { box-sizing: border-box; }
    body {
      margin: 0;
      font-family: "Segoe UI", system-ui, -apple-system, sans-serif;
      background: var(--bg);
      color: var(--text);
      min-height: 100vh;
    }
    .topbar {
      background: linear-gradient(135deg, var(--evn-blue-dark) 0%, var(--evn-blue) 70%, #1D4ED8 100%);
      color: #fff;
      padding: 20px 16px;
      border-bottom: 4px solid var(--evn-amber);
    }
    .topbar-inner {
      max-width: 1040px;
      margin: 0 auto;
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: 12px;
    }
    .brand { display: flex; align-items: center; gap: 12px; }
    .brand-mark {
      width: 44px; height: 44px;
      border-radius: 12px;
      background: var(--evn-amber);
      color: #fff;
      display: flex; align-items: center; justify-content: center;
      font-weight: 800; font-size: 20px;
    }
    .brand h1 { margin: 0; font-size: 20px; letter-spacing: -0.01em; }
    .brand p { margin: 3px 0 0; font-size: 13px; color: #DBEAFE; }
    .container { max-width: 1040px; margin: 24px auto; padding: 0 16px 40px; }
    .tabs {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      margin-bottom: 18px;
    }
    .tab-btn {
      padding: 10px 16px;
      border-radius: 10px;
      border: 1px solid var(--border);
      background: #fff;
      color: var(--muted);
      font-weight: 600;
      font-size: 14px;
      cursor: pointer;
    }
    .tab-btn.active {
      background: var(--evn-blue);
      border-color: var(--evn-blue);
      color: #fff;
    }
    .panel { display: none; }
    .panel.active { display: block; }
    .card {
      background: var(--card);
      border: 1px solid var(--border);
      border-radius: 14px;
      padding: 20px;
      margin-bottom: 18px;
      box-shadow: 0 4px 16px rgba(15, 23, 42, 0.05);
    }
    .card h2 {
      margin: 0 0 12px;
      font-size: 17px;
      color: var(--evn-blue);
    }
    .row { display: flex; flex-wrap: wrap; gap: 10px; align-items: end; }
    .field { display: flex; flex-direction: column; gap: 5px; flex: 1 1 200px; }
    label { font-size: 13px; font-weight: 600; color: var(--muted); }
    input, select, textarea {
      width: 100%;
      padding: 10px 12px;
      border-radius: 9px;
      border: 1px solid var(--border);
      background: #fff;
      color: var(--text);
      font-size: 14px;
      outline: none;
    }
    input:focus, select:focus, textarea:focus {
      border-color: var(--evn-blue);
      box-shadow: 0 0 0 3px rgba(11, 61, 145, 0.12);
    }
    .btn {
      padding: 10px 16px;
      border-radius: 9px;
      border: none;
      background: var(--evn-blue);
      color: #fff;
      font-weight: 700;
      font-size: 14px;
      cursor: pointer;
      display: inline-flex;
      align-items: center;
      justify-content: center;
      gap: 6px;
      text-decoration: none;
    }
    .btn:hover { background: var(--evn-blue-dark); }
    .btn-amber { background: var(--evn-amber); color: #fff; }
    .btn-amber:hover { background: #B45309; }
    .btn-emerald { background: var(--evn-emerald); color: #fff; }
    .btn-emerald:hover { background: #0D5E57; }
    .btn-outline {
      background: #fff;
      color: var(--evn-blue);
      border: 1px solid var(--evn-blue);
    }
    .btn-outline:hover { background: #EFF6FF; }
    .badge {
      display: inline-block;
      padding: 4px 10px;
      border-radius: 999px;
      font-size: 12px;
      font-weight: 700;
    }
    .badge-paid { background: var(--ok-bg); color: var(--ok-text); border: 1px solid #A7F3D0; }
    .badge-unpaid { background: var(--err-bg); color: var(--err-text); border: 1px solid #FECACA; }
    .grid-2 { display: grid; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); gap: 16px; }
    .kv { display: flex; justify-content: space-between; gap: 12px; padding: 6px 0; border-bottom: 1px dashed #E2E8F0; font-size: 14px; }
    .kv:last-child { border-bottom: none; }
    .kv .k { color: var(--muted); }
    .kv .v { font-weight: 600; text-align: right; }
    table { width: 100%; border-collapse: collapse; margin-top: 12px; font-size: 14px; }
    th, td { padding: 10px; border-bottom: 1px solid #E2E8F0; text-align: left; }
    th { background: #F1F5F9; color: var(--evn-blue); font-size: 12px; text-transform: uppercase; }
    td.num, th.num { text-align: right; }
    .total-box {
      margin-top: 14px;
      padding: 14px 16px;
      border-radius: 10px;
      background: #EFF6FF;
      border: 1px solid #BFDBFE;
      display: flex;
      justify-content: space-between;
      align-items: center;
      flex-wrap: wrap;
      gap: 10px;
    }
    .total-amount { font-size: 24px; font-weight: 800; color: var(--evn-blue); }
    .alert {
      padding: 12px 14px;
      border-radius: 10px;
      font-size: 14px;
      margin-top: 12px;
      display: none;
    }
    .alert.show { display: block; }
    .alert-err { background: var(--err-bg); color: var(--err-text); border: 1px solid #FECACA; }
    .alert-ok { background: var(--ok-bg); color: var(--ok-text); border: 1px solid #A7F3D0; }
    .chart-wrap {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(56px, 1fr));
      gap: 10px;
      align-items: end;
      min-height: 170px;
      padding-top: 20px;
      border-bottom: 1px solid var(--border);
    }
    .bar-col {
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 4px;
      font-size: 11px;
    }
    .bar {
      width: 100%;
      max-width: 38px;
      border-radius: 6px 6px 0 0;
      background: linear-gradient(180deg, #1D4ED8 0%, var(--evn-blue) 100%);
      min-height: 6px;
      transition: height 0.25s ease;
    }
    .bar.paid { background: linear-gradient(180deg, #14B8A6 0%, var(--evn-emerald) 100%); }
    .qr-box {
      margin-top: 14px;
      padding: 16px;
      border: 1px dashed var(--evn-blue);
      border-radius: 12px;
      background: #F8FAFC;
      display: none;
      gap: 16px;
      flex-wrap: wrap;
      align-items: center;
    }
    .qr-box.show { display: flex; }
    .qr-matrix {
      width: 128px; height: 128px;
      background: #fff;
      border: 1px solid var(--border);
      padding: 8px;
      display: grid;
      grid-template-columns: repeat(8, 1fr);
      gap: 2px;
    }
    .qr-cell { background: #E2E8F0; border-radius: 1px; }
    .qr-cell.on { background: #0F172A; }
    .hidden { display: none; }
  </style>
</head>
<body>
  <header class="topbar">
    <div class="topbar-inner">
      <div class="brand">
        <div class="brand-mark">EVN</div>
        <div>
          <h1>Cổng Khách Hàng Điện Lực – Electricity bill ProMax</h1>
          <p>Tra cứu hóa đơn tiền điện NĐ 123, thanh toán VietQR 24/7, ước tính tiền điện &amp; gửi yêu cầu trực tuyến</p>
        </div>
      </div>
      <div style="font-size:13px; color:#DBEAFE; text-align:right;">
        <div>Địa chỉ: <strong>FBU Hà Nội-31-DVH</strong></div>
        <div>Hỗ trợ khách hàng: <a href="tel:0346902527" style="color:#fff; text-decoration:underline;"><strong>0346 902 527</strong></a></div>
      </div>
    </div>
  </header>

  <main class="container">
    <div class="tabs">
      <button class="tab-btn active" onclick="switchTab('lookup', this)">Tra cứu &amp; Thanh toán VietQR</button>
      <button class="tab-btn" onclick="switchTab('estimate', this)">Ước tính tiền điện (2892/QĐ-BCT)</button>
      <button class="tab-btn" onclick="switchTab('request', this)">Yêu cầu cấp điện &amp; Khiếu nại</button>
    </div>

    <section id="tab-lookup" class="panel active">
      <div class="card">
        <h2>Tra cứu hóa đơn &amp; lịch sử sử dụng điện</h2>
        <div class="row">
          <div class="field">
            <label for="loginName">Tài khoản khách hàng</label>
            <input id="loginName" autocomplete="username" />
          </div>
          <div class="field">
            <label for="loginPassword">Mật khẩu</label>
            <input id="loginPassword" type="password" autocomplete="current-password" />
          </div>
          <input id="customerCodeInput" type="hidden" />
          <button class="btn" onclick="portalLogin()">Đăng nhập và tra cứu</button>
          <button class="btn btn-outline" onclick="portalLogout()">Đăng xuất</button>
        </div>
        <div id="lookupAlert" class="alert alert-err"></div>
      </div>

      <div id="overviewResult" class="hidden">
        <div class="grid-2">
          <div class="card">
            <h2>Thông tin khách hàng</h2>
            <div id="customerInfoKv"></div>
          </div>
          <div class="card">
            <div style="display:flex; justify-content:space-between; align-items:center; gap:8px; margin-bottom:10px;">
              <h2 style="margin:0;">Hóa đơn mới nhất</h2>
              <span id="invoiceStatusBadge" class="badge"></span>
            </div>
            <div id="invoiceInfoKv"></div>
            <div id="invoiceActions" style="margin-top:14px; display:flex; flex-wrap:wrap; gap:8px;"></div>
          </div>
        </div>

        <div id="qrSection" class="card hidden">
          <h2>Thanh toán trực tuyến bằng mã VietQR động</h2>
          <div id="qrBox" class="qr-box">
            <div id="qrMatrix" class="qr-matrix"></div>
            <div style="flex:1; min-width:220px;">
              <div id="qrDetails" style="font-size:13px; line-height:1.6;"></div>
              <div style="margin-top:12px; display:flex; gap:10px; flex-wrap:wrap;">
                <button class="btn btn-emerald" onclick="verifyVietQrPay()">Kiểm tra giao dịch SePay</button>
              </div>
            </div>
          </div>
          <div id="payAlert" class="alert alert-ok"></div>
        </div>

        <div class="card">
          <h2>Chi tiết bậc thang tính tiền điện</h2>
          <table>
            <thead>
              <tr>
                <th>Bậc / Nhóm</th>
                <th class="num">Sản lượng (kWh)</th>
                <th class="num">Đơn giá (đ)</th>
                <th class="num">Thành tiền (đ)</th>
              </tr>
            </thead>
            <tbody id="tierTableBody"></tbody>
          </table>
          <div id="invoiceTotalBox" class="total-box"></div>
        </div>

        <div class="card">
          <h2>Biểu đồ sản lượng điện tiêu thụ các kỳ gần nhất (kWh)</h2>
          <div id="historyChart" class="chart-wrap"></div>
        </div>
      </div>
    </section>

    <section id="tab-estimate" class="panel">
      <div class="card">
        <h2>Công cụ ước tính tiền điện sinh hoạt (Biểu giá 5 bậc 2892/QĐ-BCT + VAT 8%)</h2>
        <div class="row">
          <div class="field">
            <label for="estKwh">Sản lượng dự kiến (kWh)</label>
            <input id="estKwh" type="number" min="0" value="350" />
          </div>
          <div class="field">
            <label for="estHouseholds">Số hộ dùng chung công tơ</label>
            <input id="estHouseholds" type="number" min="1" max="50" value="1" />
          </div>
          <button class="btn" onclick="estimateBill()">Tính tiền dự kiến</button>
        </div>
        <div id="estAlert" class="alert alert-err"></div>
        <div id="estResult" class="hidden">
          <table>
            <thead>
              <tr>
                <th>Bậc thang</th>
                <th class="num">kWh</th>
                <th class="num">Đơn giá (đ)</th>
                <th class="num">Thành tiền (đ)</th>
              </tr>
            </thead>
            <tbody id="estBody"></tbody>
          </table>
          <div id="estTotalBox" class="total-box"></div>
        </div>
      </div>
    </section>

    <section id="tab-request" class="panel">
      <div class="card">
        <h2>Gửi yêu cầu cấp điện mới / kiểm tra công tơ / khiếu nại hóa đơn</h2>
        <div class="grid-2">
          <div class="field">
            <label for="reqCustomerCode">Mã khách hàng (nếu đã có)</label>
            <input id="reqCustomerCode" type="text" placeholder="PE01001289 (có thể để trống nếu cấp mới)" />
          </div>
          <div class="field">
            <label for="reqType">Loại yêu cầu</label>
            <select id="reqType">
              <option value="NewConnection">Đăng ký cấp điện mới</option>
              <option value="BillingComplaint">Khiếu nại chỉ số / kiểm tra công tơ / hóa đơn</option>
              <option value="ContractChange">Thay đổi định mức / mục đích / di dời công tơ</option>
            </select>
          </div>
          <div class="field">
            <label for="reqName">Họ và tên người gửi</label>
            <input id="reqName" type="text" placeholder="Nguyễn Văn A" />
          </div>
          <div class="field">
            <label for="reqPhone">Số điện thoại liên hệ (tối đa 10 số)</label>
            <input id="reqPhone" type="tel" inputmode="numeric" maxlength="10" placeholder="0901234567" oninput="this.value=this.value.replace(/\D/g,'').slice(0,10)" />
          </div>
        </div>
        <div class="field" style="margin-top:10px;">
          <label for="reqAddress">Địa chỉ sử dụng điện</label>
          <input id="reqAddress" type="text" placeholder="Số nhà, đường, phường/xã..." />
        </div>
        <div class="field" style="margin-top:10px;">
          <label for="reqDesc">Nội dung chi tiết</label>
          <textarea id="reqDesc" rows="3" placeholder="Mô tả nhu cầu cấp điện hoặc nội dung khiếu nại..."></textarea>
        </div>
        <div style="margin-top:14px;">
          <button class="btn btn-amber" onclick="submitPortalRequest()">Gửi yêu cầu trực tuyến</button>
        </div>
        <div id="reqAlert" class="alert"></div>
      </div>

      <div id="reqHistoryCard" class="card hidden">
        <h2>Yêu cầu gần đây của khách hàng</h2>
        <table>
          <thead>
            <tr>
              <th>Mã yêu cầu</th>
              <th>Loại</th>
              <th>Nội dung</th>
              <th>Trạng thái</th>
              <th>Phản hồi điện lực</th>
            </tr>
          </thead>
          <tbody id="reqHistoryBody"></tbody>
        </table>
      </div>
    </section>
  </main>

  <script>
    const fmt = (n) => new Intl.NumberFormat('vi-VN').format(Number(n || 0)) + ' đ';
    const fmtKwh = (n) => new Intl.NumberFormat('vi-VN').format(Number(n || 0)) + ' kWh';
    let currentInvoiceId = null;
    let token = '';
    const authHeaders = () => token ? { Authorization: 'Bearer ' + token } : {};
    const escapeHtml = value => String(value ?? '').replace(/[&<>"']/g, c => '&#' + c.charCodeAt(0) + ';');

    async function portalLogin() {
      if (token) return showAlert('lookupAlert', 'Hãy đăng xuất trước khi đổi tài khoản.', false);
      const password = document.getElementById('loginPassword');
      const body = JSON.stringify({ username: document.getElementById('loginName').value.trim(), password: password.value });
      password.value = '';
      try {
        const res = await fetch('/api/v1/auth/login', {method:'POST', headers:{'Content-Type':'application/json'}, body});
        const data = await res.json();
        if (!res.ok || data.user?.role !== 'Customer' || !data.user.customerCode)
          return showAlert('lookupAlert', data.error || 'Cần tài khoản khách hàng hợp lệ.', false);
        token = data.token;
        document.getElementById('customerCodeInput').value = data.user.customerCode;
        await loadCustomerOverview();
      } catch { showAlert('lookupAlert', 'Không kết nối được máy chủ.', false); }
    }

    async function portalLogout() {
      try { await fetch('/api/auth/logout', { method:'POST', headers:authHeaders() }); }
      finally { token = ''; document.getElementById('overviewResult').classList.add('hidden'); location.reload(); }
    }

    async function openInvoice(id, type) {
      const res = await fetch('/api/v1/invoices/' + id + '/' + type, {headers:authHeaders()});
      if (!res.ok) return showAlert('lookupAlert', 'Không tải được hóa đơn. Kiểm tra phiên đăng nhập.', false);
      const link = document.createElement('a');
      link.href = URL.createObjectURL(await res.blob());
      if (type === 'xml') link.download = 'HoaDon-' + id + '.xml';
      else { link.target = '_blank'; link.rel = 'noopener'; }
      link.click();
      setTimeout(() => URL.revokeObjectURL(link.href), 60000);
    }

    function switchTab(name, btn) {
      document.querySelectorAll('.panel').forEach(p => p.classList.remove('active'));
      document.querySelectorAll('.tab-btn').forEach(b => b.classList.remove('active'));
      document.getElementById('tab-' + name).classList.add('active');
      if (btn) btn.classList.add('active');
    }

    function showAlert(id, msg, isOk) {
      const el = document.getElementById(id);
      el.className = 'alert show ' + (isOk ? 'alert-ok' : 'alert-err');
      el.textContent = msg;
    }

    function hideAlert(id) {
      const el = document.getElementById(id);
      el.className = 'alert';
      el.textContent = '';
    }

    async function loadCustomerOverview() {
      hideAlert('lookupAlert');
      hideAlert('payAlert');
      const code = document.getElementById('customerCodeInput').value.trim();
      if (!code) {
        showAlert('lookupAlert', 'Vui lòng nhập mã khách hàng.', false);
        return;
      }

      try {
        const res = await fetch('/api/v1/portal/overview?customerCode=' + encodeURIComponent(code), {headers:authHeaders()});
        const data = await res.json();
        if (!res.ok || !data) {
          document.getElementById('overviewResult').classList.add('hidden');
          showAlert('lookupAlert', data?.error || 'Không tìm thấy khách hàng.', false);
          return;
        }

        document.getElementById('overviewResult').classList.remove('hidden');
        document.getElementById('reqCustomerCode').value = data.customerCode;

        document.getElementById('customerInfoKv').innerHTML = `
          <div class="kv"><span class="k">Mã khách hàng</span><span class="v">${escapeHtml(data.customerCode)}</span></div>
          <div class="kv"><span class="k">Họ tên / Đơn vị</span><span class="v">${escapeHtml(data.customerName)}</span></div>
          <div class="kv"><span class="k">Địa chỉ</span><span class="v">${escapeHtml(data.address || '-')}</span></div>
          <div class="kv"><span class="k">Điện thoại</span><span class="v">${escapeHtml(data.phone || '-')}</span></div>
          <div class="kv"><span class="k">Định mức hộ dùng chung</span><span class="v">${escapeHtml(data.householdCount)} hộ</span></div>
        `;

        const inv = data.latestInvoice;
        const qrSection = document.getElementById('qrSection');
        const qrBox = document.getElementById('qrBox');
        qrBox.classList.remove('show');

        if (!inv) {
          currentInvoiceId = null;
          document.getElementById('invoiceStatusBadge').className = 'badge badge-unpaid';
          document.getElementById('invoiceStatusBadge').textContent = 'Chưa có hóa đơn';
          document.getElementById('invoiceInfoKv').innerHTML = '<div style="color:var(--muted); font-size:14px;">Khách hàng chưa phát sinh hóa đơn trong hệ thống.</div>';
          document.getElementById('invoiceActions').innerHTML = '';
          document.getElementById('tierTableBody').innerHTML = '';
          document.getElementById('invoiceTotalBox').innerHTML = '';
          qrSection.classList.add('hidden');
        } else {
          currentInvoiceId = inv.invoiceId;
          const badge = document.getElementById('invoiceStatusBadge');
          badge.className = 'badge ' + (inv.isPaid ? 'badge-paid' : 'badge-unpaid');
          badge.textContent = inv.isPaid ? 'Đã thanh toán' : 'Chưa thanh toán';

          document.getElementById('invoiceInfoKv').innerHTML = `
            <div class="kv"><span class="k">Số hóa đơn</span><span class="v">${escapeHtml(inv.invoiceNumber)}</span></div>
            <div class="kv"><span class="k">Kỳ hóa đơn</span><span class="v">${String(inv.periodMonth).padStart(2, '0')}/${escapeHtml(inv.periodYear)}</span></div>
            <div class="kv"><span class="k">Công tơ / Chỉ số</span><span class="v">${escapeHtml(inv.meterSerialSnapshot)} (${escapeHtml(inv.oldIndex)} → ${escapeHtml(inv.newIndex)})</span></div>
            <div class="kv"><span class="k">Sản lượng</span><span class="v">${fmtKwh(inv.consumptionKwh)}</span></div>
            <div class="kv"><span class="k">Biểu giá áp dụng</span><span class="v">${escapeHtml(inv.tariffSourceSnapshot)}</span></div>
          `;

          let actionsHtml = `
            <button class="btn btn-outline" onclick="openInvoice(${escapeHtml(inv.invoiceId)}, 'pdf')">Xem bản thể hiện A4</button>
            <button class="btn btn-outline" onclick="openInvoice(${escapeHtml(inv.invoiceId)}, 'xml')">Tải XML NĐ 123</button>
          `;
          if (!inv.isPaid) {
            actionsHtml += `<button class="btn btn-amber" onclick="openDynamicQr(${escapeHtml(inv.invoiceId)})">Thanh toán VietQR</button>`;
            qrSection.classList.remove('hidden');
          } else {
            qrSection.classList.add('hidden');
          }
          document.getElementById('invoiceActions').innerHTML = actionsHtml;

          document.getElementById('tierTableBody').innerHTML = (inv.lines || []).map(l => `
            <tr>
              <td>Bậc ${escapeHtml(l.tierOrder)}: ${escapeHtml(l.tierDescription)}</td>
              <td class="num">${escapeHtml(l.kwh)}</td>
              <td class="num">${new Intl.NumberFormat('vi-VN').format(l.unitPriceVnd)}</td>
              <td class="num">${fmt(l.lineAmountVnd)}</td>
            </tr>
          `).join('');

          document.getElementById('invoiceTotalBox').innerHTML = `
            <div>Tiền điện trước thuế: <strong>${fmt(inv.subtotalVnd)}</strong> · VAT (${(inv.vatBasisPoints / 100).toFixed(0)}%): <strong>${fmt(inv.vatAmountVnd)}</strong></div>
            <div class="total-amount">${fmt(inv.totalVnd)}</div>
          `;
        }

        renderHistoryChart(data.history || []);
        renderRequests(data.requests || []);
      } catch (err) {
        showAlert('lookupAlert', 'Không thể kết nối máy chủ API.', false);
      }
    }

    function renderHistoryChart(history) {
      const chart = document.getElementById('historyChart');
      if (!history.length) {
        chart.innerHTML = '<div style="color:var(--muted); font-size:13px;">Chưa có dữ liệu lịch sử tiêu thụ.</div>';
        return;
      }

      const maxKwh = Math.max(...history.map(h => h.consumptionKwh), 1);
      chart.innerHTML = history.map(h => {
        const px = Math.max(12, Math.round((h.consumptionKwh / maxKwh) * 120));
        return `
          <div class="bar-col" title="${escapeHtml(h.label)}: ${fmtKwh(h.consumptionKwh)} - ${fmt(h.totalVnd)}">
            <div style="font-weight:700; color:var(--text);">${escapeHtml(h.consumptionKwh)}</div>
            <div class="bar ${escapeHtml(h.isPaid ? 'paid' : '')}" style="height:${px}px;"></div>
            <div style="color:var(--muted);">${escapeHtml(h.label)}</div>
          </div>
        `;
      }).join('');
    }

    async function openDynamicQr(invoiceId) {
      hideAlert('payAlert');
      const res = await fetch('/api/v1/portal/create-qr', {
        method: 'POST',
        headers: { ...authHeaders(), 'Content-Type': 'application/json' },
        body: JSON.stringify({ invoiceId })
      });
      const qr = await res.json();
      if (!res.ok) {
        showAlert('lookupAlert', qr.error || 'Không tạo được mã VietQR.', false);
        return;
      }

      const matrix = document.getElementById('qrMatrix');
      if (qr.qrImageUrl) {
        matrix.style.display = 'block';
        matrix.style.width = 'auto';
        matrix.style.padding = '0';
        matrix.innerHTML = `<img src="${escapeHtml(qr.qrImageUrl)}" alt="VietQR TPBank" style="width:190px;height:auto;border-radius:8px;background:#fff;padding:6px;border:1px solid #cbd5e1;" onerror="this.style.display='none'" />`;
      } else {
        const seed = qr.qrPayload || qr.bankReferenceCode;
        let cells = '';
        for (let i = 0; i < 64; i++) {
          const ch = seed.charCodeAt(i % seed.length) + i;
          const on = (ch % 2 === 0) || (i < 10 && i % 2 === 0);
          cells += `<div class="qr-cell ${on ? 'on' : ''}"></div>`;
        }
        matrix.innerHTML = cells;
      }

      document.getElementById('qrDetails').innerHTML = `
        <div><strong>Ngân hàng:</strong> ${escapeHtml(qr.bankName || 'TPBank')} · <strong>STK:</strong> <code>${escapeHtml(qr.accountNumber || '10007032005')}</code> · <strong>Chủ TK:</strong> ${escapeHtml(qr.accountHolderName || 'PHAN VAN MY')}</div>
        <div><strong>Số hóa đơn:</strong> ${escapeHtml(qr.invoiceNumber)} · <strong>Số tiền:</strong> <span style="color:var(--evn-red); font-weight:800;">${fmt(qr.amountVnd)}</span></div>
        <div><strong>Mã tham chiếu giao dịch:</strong> <code>${escapeHtml(qr.bankReferenceCode)}</code></div>
        <div><strong>Nội dung chuyển khoản:</strong> <code>${escapeHtml(qr.transferContent)}</code></div>
      `;
      document.getElementById('qrBox').classList.add('show');
    }

    async function verifyVietQrPay() {
      if (!currentInvoiceId) return;
      const res = await fetch('/api/v1/payments/verify-sepay', {
        method: 'POST',
        headers: { ...authHeaders(), 'Content-Type': 'application/json' },
        body: JSON.stringify({ invoiceId: currentInvoiceId })
      });
      const data = await res.json();
      if (!res.ok || !data.paid) {
        showAlert('lookupAlert', data.message || data.error || 'Thanh toán VietQR thất bại.', false);
        return;
      }

      await loadCustomerOverview();
      document.getElementById('qrSection').classList.remove('hidden');
      showAlert('payAlert', data.message || 'Thanh toán VietQR thành công!', true);
    }

    async function estimateBill() {
      hideAlert('estAlert');
      const kwh = Number(document.getElementById('estKwh').value || 0);
      const householdCount = Number(document.getElementById('estHouseholds').value || 1);
      const res = await fetch(`/api/v1/portal/estimate?kwh=${kwh}&householdCount=${householdCount}`);
      const data = await res.json();
      if (!res.ok) {
        document.getElementById('estResult').classList.add('hidden');
        showAlert('estAlert', data.error || 'Dữ liệu ước tính không hợp lệ.', false);
        return;
      }

      document.getElementById('estResult').classList.remove('hidden');
      document.getElementById('estBody').innerHTML = (data.lines || []).map(l => `
        <tr>
          <td>Bậc ${escapeHtml(l.tierOrder)}: ${escapeHtml(l.tierDescription)}</td>
          <td class="num">${escapeHtml(l.kwh)}</td>
          <td class="num">${new Intl.NumberFormat('vi-VN').format(l.unitPriceVnd)}</td>
          <td class="num">${fmt(l.lineAmountVnd)}</td>
        </tr>
      `).join('');

      document.getElementById('estTotalBox').innerHTML = `
        <div>Trước thuế: <strong>${fmt(data.subtotalVnd)}</strong> · VAT (${(data.vatBasisPoints / 100).toFixed(0)}%): <strong>${fmt(data.vatAmountVnd)}</strong></div>
        <div class="total-amount">${fmt(data.totalVnd)}</div>
      `;
    }

    async function submitPortalRequest() {
      hideAlert('reqAlert');
      const phoneVal = document.getElementById('reqPhone').value.replace(/\D/g, '').slice(0, 10);
      document.getElementById('reqPhone').value = phoneVal;
      if (phoneVal.length > 10 || (phoneVal.length > 0 && !/^\d+$/.test(phoneVal))) {
        showAlert('reqAlert', 'Số điện thoại chỉ được nhập chữ số và tối đa 10 chữ số.', false);
        return;
      }
      const payload = {
        customerCode: document.getElementById('reqCustomerCode').value.trim() || null,
        requestType: document.getElementById('reqType').value,
        applicantName: document.getElementById('reqName').value.trim(),
        phone: phoneVal,
        address: document.getElementById('reqAddress').value.trim(),
        description: document.getElementById('reqDesc').value.trim()
      };

      const res = await fetch('/api/v1/portal/requests', {
        method: 'POST',
        headers: { ...authHeaders(), 'Content-Type': 'application/json' },
        body: JSON.stringify(payload)
      });
      const data = await res.json();
      if (!res.ok) {
        showAlert('reqAlert', data.error || 'Vui lòng kiểm tra thông tin yêu cầu.', false);
        return;
      }

      showAlert('reqAlert', `Đã tiếp nhận yêu cầu mã ${escapeHtml(data.requestCode)}. Điện lực sẽ liên hệ SĐT ${escapeHtml(data.phone)}.`, true);
      document.getElementById('reqDesc').value = '';
      if (payload.customerCode) {
        document.getElementById('customerCodeInput').value = payload.customerCode;
        await loadCustomerOverview();
      }
    }

    function renderRequests(requests) {
      const card = document.getElementById('reqHistoryCard');
      if (!requests.length) {
        card.classList.add('hidden');
        return;
      }
      card.classList.remove('hidden');
      document.getElementById('reqHistoryBody').innerHTML = requests.map(r => `
        <tr>
          <td><strong>${escapeHtml(r.requestCode)}</strong></td>
          <td>${escapeHtml(r.requestType)}</td>
          <td>${escapeHtml(r.description)}</td>
          <td>${escapeHtml(r.status)}</td>
          <td>${escapeHtml(r.responseNote || 'Đang chờ tiếp nhận')}</td>
        </tr>
      `).join('');
    }

    document.getElementById('loginPassword').addEventListener('keydown', e => {
      if (e.key === 'Enter') portalLogin();
    });
  </script>
</body>
</html>
""";
}
