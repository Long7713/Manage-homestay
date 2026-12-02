/* ============================================================================
 * HENRY HOMESTAY — LIVE C# ASP.NET CORE MVC BRIDGE
 * Kết nối trực tiếp giao diện HTML/CSS/JS với CSDL thông qua Controllers & BLL
 * ============================================================================ */
window.HenryLive = (function () {
  const escHtml = (str) => String(str ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');

  const money = (v) => new Intl.NumberFormat('vi-VN').format(Math.round(v || 0)) + ' ₫';
  const fmtDateVi = (isoStr) => {
    if (!isoStr) return '';
    const d = new Date(isoStr.slice(0, 10) + 'T12:00:00');
    return d.toLocaleDateString('vi-VN', { day: '2-digit', month: 'long', year: 'numeric' });
  };

  const STATUS_META = {
    PENDING_PAYMENT:      { label: 'Đang chờ thanh toán', cls: 'status-pending-payment',      dot: 'dot-pending-payment' },
    WAITING_CONFIRMATION: { label: 'Chờ xác nhận',        cls: 'status-waiting-confirmation', dot: 'dot-waiting-confirmation' },
    CONFIRMED:            { label: 'Đã xác nhận',         cls: 'status-confirmed',            dot: 'dot-confirmed' },
    CHECKED_IN:           { label: 'Đang lưu trú',        cls: 'status-checked-in',           dot: 'dot-checked-in' },
    COMPLETED:            { label: 'Đã trả phòng',        cls: 'status-completed',            dot: 'dot-completed' },
    CANCELLED:            { label: 'Đã hủy phòng',        cls: 'status-cancelled',            dot: 'dot-cancelled' }
  };
  const getStatusMeta = (status, fallbackLabel) => {
    const m = STATUS_META[status];
    if (m) return m;
    return { label: fallbackLabel || status || '', cls: '', dot: '' };
  };

  const CANCEL_SUB_CATEGORIES = [
    { key: 'WAITING_REFUND', label: 'Đang chờ hoàn tiền', btnCls: 'sub-waiting' },
    { key: 'REFUNDED',       label: 'Đã hoàn tiền',       btnCls: 'sub-refunded' },
    { key: 'NO_REFUND',      label: 'Không hoàn tiền',    btnCls: 'sub-no-refund' }
  ];

  const getCancelSubKey = (b) => {
    if (b && b.refundStatus === 'WAITING_REFUND') return 'WAITING_REFUND';
    if (b && b.refundStatus === 'REFUNDED') return 'REFUNDED';
    return 'NO_REFUND';
  };

  const getCancelRefundInfo = (b) => {
    const subKey = getCancelSubKey(b);
    const paid = Number(b && b.paidAmount) || 0;
    if (subKey === 'WAITING_REFUND') {
      const reasonText = 'Hủy trước 24h trước giờ nhận phòng';
      return {
        subKey,
        boxCls: 'is-waiting',
        badgeLabel: 'Đang chờ hoàn tiền',
        badgeCls: 'refund-waiting',
        reasonText,
        detailNote: `Lý do: ${reasonText}` + (paid > 0 ? ` · Chờ hoàn: ${money(paid)}` : '')
      };
    }
    if (subKey === 'REFUNDED') {
      const reasonText = 'Hủy trước 24h trước giờ nhận phòng';
      return {
        subKey,
        boxCls: 'is-refunded',
        badgeLabel: 'Đã hoàn tiền',
        badgeCls: 'refund-done',
        reasonText,
        detailNote: `Lý do: ${reasonText}` + (paid > 0 ? ` · Đã hoàn: ${money(paid)}` : '')
      };
    }

    const raw = String((b && b.cancelReason) || '').toLowerCase();
    let reasonText;
    if (raw.includes('quá thời gian') || raw.includes('hết hạn')) {
      reasonText = 'Quá thời gian thanh toán';
    } else if (b && b.refundStatus === 'NO_REFUND') {
      reasonText = 'Hủy đơn sau 24h trước giờ nhận phòng';
    } else if (raw) {
      let isWithin24h = false;
      if (b && b.cancelledAt && b.checkInDate) {
        const cancelledMs = new Date(b.cancelledAt).getTime();
        const checkIn14hMs = new Date(String(b.checkInDate).slice(0, 10) + 'T14:00:00').getTime();
        if (Number.isFinite(cancelledMs) && Number.isFinite(checkIn14hMs)) {
          isWithin24h = ((checkIn14hMs - cancelledMs) / 3600000) < 24;
        }
      }
      reasonText = isWithin24h
        ? 'Hủy đơn sau 24h trước giờ nhận phòng'
        : 'Khách tự hủy khi chưa thanh toán';
    } else {
      reasonText = paid <= 0
        ? 'Quá thời gian thanh toán'
        : 'Hủy đơn sau 24h trước giờ nhận phòng';
    }

    return {
      subKey,
      boxCls: 'is-no-refund',
      badgeLabel: 'Không hoàn tiền',
      badgeCls: 'refund-none',
      reasonText,
      detailNote: `Lý do: ${reasonText}`
    };
  };

  function isUserAuthenticated() {
    if (document.body && document.body.dataset.auth === 'guest') {
      if (typeof HenryData !== 'undefined') HenryData.currentUser = null;
      return false;
    }
    if (location.protocol.startsWith('http')) {
      return typeof HenryData !== 'undefined' && !!HenryData.currentUser;
    }
    const hasAuthCookie = document.cookie.split(';').some(c => c.trim().startsWith('HenryUserId='));
    const hasLocalFlag = localStorage.getItem('henry-logged-in') === '1';
    if (!hasAuthCookie && !hasLocalFlag) {
      if (typeof HenryData !== 'undefined') HenryData.currentUser = null;
      return false;
    }
    return typeof HenryData !== 'undefined' && !!HenryData.currentUser;
  }

  // Immediately enforce auth state before any rendering
  isUserAuthenticated();

  function showAuthRequiredModal() {
    if (typeof showToast === 'function') {
      showToast('Vui lòng đăng nhập hoặc đăng ký tài khoản để đặt phòng!');
    } else if (typeof Henry !== 'undefined' && typeof Henry.toast === 'function') {
      Henry.toast('Vui lòng đăng nhập hoặc đăng ký tài khoản để đặt phòng!');
    }

    let modal = document.getElementById('authRequiredModal');
    if (!modal) {
      modal = document.createElement('div');
      modal.id = 'authRequiredModal';
      modal.setAttribute('data-purpose', 'auth-required-modal');
      modal.style.cssText = 'position:fixed;inset:0;z-index:9999;display:flex;align-items:center;justify-content:center;padding:16px;background:rgba(24,18,12,0.65);backdrop-filter:blur(6px);';
      modal.innerHTML = `
        <div style="position:relative;width:100%;max-width:480px;background:#fff;border-radius:24px;padding:32px 28px;box-shadow:0 25px 50px -12px rgba(0,0,0,0.35);border:1px solid #e8ded5;text-align:center;font-family:'Plus Jakarta Sans',system-ui,sans-serif;color:#2A1D17;">
          <button type="button" onclick="closeAuthRequiredModal()" aria-label="Đóng" style="position:absolute;top:16px;right:16px;width:36px;height:36px;border-radius:50%;border:1px solid #e7e5e4;background:#fafaf9;color:#57534e;display:flex;align-items:center;justify-content:center;cursor:pointer;font-size:18px;">✕</button>
          <div style="width:56px;height:56px;margin:0 auto 16px;border-radius:50%;background:rgba(165,129,86,0.16);border:1px solid rgba(165,129,86,0.4);color:#A58156;display:flex;align-items:center;justify-content:center;">
            <svg width="26" height="26" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="11" width="18" height="11" rx="2" ry="2"></rect><path d="M7 11V7a5 5 0 0 1 10 0v4"></path></svg>
          </div>
          <h2 style="font-family:'Playfair Display',Georgia,serif;font-size:24px;font-weight:700;color:#2A1D17;margin:0 0 12px;">Yêu cầu đăng nhập để đặt phòng</h2>
          <p style="font-size:14px;line-height:1.65;color:#57534e;margin:0 0 24px;">Quý khách vui lòng đăng nhập tài khoản để đặt phòng tại HENRY Homestay. Nếu chưa có tài khoản, quý khách có thể đăng ký miễn phí chỉ trong 1 phút.</p>
          <div style="display:flex;flex-direction:column;gap:10px;">
            <div style="display:grid;grid-template-columns:1fr 1fr;gap:12px;">
              <a href="login.html" data-purpose="modal-login-btn" style="display:inline-flex;align-items:center;justify-content:center;padding:12px 18px;border-radius:9999px;background:#2A1D17;color:#fff;font-weight:600;font-size:14px;text-decoration:none;transition:all .2s;">Đăng nhập ngay</a>
              <a href="register.html" data-purpose="modal-register-btn" style="display:inline-flex;align-items:center;justify-content:center;padding:12px 18px;border-radius:9999px;border:1px solid #A58156;background:#faf7f2;color:#2A1D17;font-weight:600;font-size:14px;text-decoration:none;transition:all .2s;">Đăng ký tài khoản</a>
            </div>
            <button type="button" onclick="closeAuthRequiredModal()" style="margin-top:4px;padding:10px;border-radius:9999px;border:none;background:transparent;color:#78716c;font-weight:600;font-size:13px;cursor:pointer;">Đóng</button>
          </div>
        </div>
      `;
      modal.addEventListener('click', (e) => {
        if (e.target === modal) closeAuthRequiredModal();
      });
      document.body.appendChild(modal);
    } else {
      modal.classList.remove('hidden');
      modal.style.display = 'flex';
    }
    document.body.style.overflow = 'hidden';
  }

  function closeAuthRequiredModal() {
    const modal = document.getElementById('authRequiredModal');
    if (modal) {
      modal.classList.add('hidden');
      modal.style.display = 'none';
      document.body.style.overflow = '';
    }
  }

  window.showAuthRequiredModal = showAuthRequiredModal;
  window.closeAuthRequiredModal = closeAuthRequiredModal;
  window.showBookingAuthModal = showAuthRequiredModal;
  window.closeBookingAuthModal = closeAuthRequiredModal;

  async function postJson(url, payload) {
    try {
      const res = await fetch(url, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(payload)
      });
      if (!res.ok) {
        let errData = null;
        try { errData = await res.json(); } catch {}
        return {
          success: false,
          message: (errData && errData.message) || 'Không thể kết nối máy chủ. Vui lòng thử lại.'
        };
      }
      return await res.json();
    } catch {
      return { success: false, message: 'Không thể kết nối máy chủ. Vui lòng thử lại.' };
    }
  }

  function syncHeaderUser() {
    document.querySelectorAll('header nav a[href="rooms.html"], #main-navigation a[href="rooms.html"], [data-purpose="nav-links"] a[href="rooms.html"]').forEach(a => a.remove());
    const authed = isUserAuthenticated();

    const u = authed && typeof HenryData !== 'undefined' ? HenryData.currentUser : null;

    if (u) {
      // Standard & Legacy header: remove avatar badge (VV) and keep account name only
      document.querySelectorAll('.account-button .avatar, [data-purpose="user-menu"] [data-purpose="user-avatar"]').forEach(el => el.remove());
      document.querySelectorAll('.account-button .account-name').forEach(el => {
        el.textContent = u.fullName;
      });
      document.querySelectorAll('[data-purpose="user-menu"] [data-purpose="user-name"]').forEach(el => {
        el.textContent = u.fullName;
      });

      const menus = document.querySelectorAll('#account-dropdown, .legacy-user-menu');
      menus.forEach(menu => {
        menu.innerHTML =
          `<a href="profile.html">Thông tin cá nhân</a>` +
          `<a href="profile.html#bookings">Đơn đặt phòng của tôi</a>` +
          `<a href="login.html" data-action="logout">Đăng xuất</a>`;
      });
    } else {
      // Unauthenticated state: ensure 2 buttons (Đăng nhập & Đăng ký) are displayed on ALL pages
      document.querySelectorAll('.account-wrap').forEach(wrap => {
        if (!wrap.querySelector('[data-purpose="login-button"]')) {
          wrap.className = 'account-wrap auth-buttons-wrap';
          wrap.setAttribute('data-purpose', 'guest-auth-buttons');
          wrap.innerHTML =
            `<a class="header-auth-btn header-login-btn" data-purpose="login-button" href="login.html">Đăng nhập</a>` +
            `<a class="header-auth-btn header-register-btn" data-purpose="register-button" href="register.html">Đăng ký</a>`;
        }
      });

      document.querySelectorAll('[data-purpose="user-menu"]').forEach(wrap => {
        if (wrap.classList.contains('account-wrap')) return;
        if (!wrap.querySelector('[data-purpose="guest-auth-buttons"]')) {
          const guestBtns = document.createElement('div');
          guestBtns.setAttribute('data-purpose', 'guest-auth-buttons');
          guestBtns.className = 'flex items-center gap-2 sm:gap-2.5';
          guestBtns.innerHTML =
            `<a class="px-4 py-2 rounded-full border border-stone-300 bg-white hover:bg-stone-50 hover:border-brand-goldAccent text-brand-brownDark hover:text-brand-goldAccent text-xs sm:text-sm font-semibold transition-all shadow-sm" data-purpose="login-button" href="login.html">Đăng nhập</a>` +
            `<a class="px-4 py-2 rounded-full bg-brand-brownDark hover:bg-brand-goldAccent text-white text-xs sm:text-sm font-semibold transition-all shadow-sm" data-purpose="register-button" href="register.html">Đăng ký</a>`;
          const oldPill = wrap.querySelector('[data-purpose="user-account-pill"]') || wrap.querySelector('div');
          if (oldPill) oldPill.replaceWith(guestBtns);
          else wrap.prepend(guestBtns);
        }
      });
    }

    document.querySelectorAll('[data-action="logout"], nav.account-nav a[href="login.html"]').forEach(link => {
      if (link.dataset.boundLogout === '1') return;
      link.dataset.boundLogout = '1';
      link.addEventListener('click', async (e) => {
        e.preventDefault();
        try {
          localStorage.removeItem('henry-logged-in');
          localStorage.removeItem('henry-user');
        } catch {}
        document.cookie = 'HenryUserId=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT';
        try { await fetch('/api/auth/logout', { method: 'POST' }); } catch {}
        location.href = 'login.html';
      });
    });
  }

  function initHomePage() {
    if (typeof HenryData === 'undefined' || !Array.isArray(HenryData.rooms) || !HenryData.rooms.length) return;
    const track = document.getElementById('roomsCarouselTrack');
    const allGrid = document.getElementById('allRoomsGrid') || document.querySelector('[data-purpose="available-rooms-section"] .grid');
    if (!track && !allGrid) return;

    const getTypeLabel = (type) => type === 'studio' ? 'STUDIO' : type === 'family' ? 'PHÒNG GIA ĐÌNH' : '1 PHÒNG NGỦ';
    const getTypeTitle = (type) => type === 'studio' ? 'Studio' : type === 'family' ? 'Phòng gia đình' : '1 Phòng ngủ';

    if (track) {
      track.innerHTML = HenryData.rooms.map(r => {
        const href = `room-detail.html?room=${encodeURIComponent(r.id)}`;
        return `
          <article class="flex-none w-[275px] sm:w-[290px] rounded-lg overflow-hidden bg-brand-cardBrown shadow-xl flex flex-col group transition-transform duration-300 hover:-translate-y-1" data-purpose="room-card">
            <div class="relative h-[310px] w-full overflow-hidden bg-stone-300">
              <a href="${href}" class="block w-full h-full">
                <img alt="${escHtml(r.name)}" class="w-full h-full object-cover object-center group-hover:scale-105 transition-transform duration-500" loading="lazy" src="assets/images/${escHtml(r.image || 'photo-02.jpg')}">
              </a>
            </div>
            <div class="p-4 sm:p-5 flex-1 flex flex-col justify-between text-stone-200">
              <div>
                <p class="text-[10px] uppercase tracking-wider font-semibold text-brand-champagne mb-1">${escHtml(getTypeLabel(r.type))} · ${Number(r.guests) || 1} KHÁCH</p>
                <h3 class="font-serif text-lg font-bold text-white tracking-wide mb-1"><a href="${href}" class="hover:text-brand-goldLight transition-colors">${escHtml(r.name)}</a></h3>
                <p class="text-[11px] uppercase tracking-wider text-stone-300/80 font-light">${Number(r.area) || 0}M² · ${escHtml(r.view)} · ${escHtml(r.bed)}</p>
              </div>
              <div class="mt-4 pt-3 border-t border-stone-700/60 flex items-center justify-between">
                <div>
                  <span class="text-sm font-bold text-white">${escHtml(money(r.price))}</span>
                  <p class="text-[9px] uppercase tracking-wider text-stone-400">/ ĐÊM · ĐÃ BAO GỒM THUẾ</p>
                </div>
                <a aria-label="Chi tiết ${escHtml(r.name)}" class="w-7 h-7 rounded-full bg-stone-700/60 hover:bg-brand-goldAccent flex items-center justify-center text-white transition-colors" href="${href}">
                  <svg class="w-3.5 h-3.5" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path d="M9 5l7 7-7 7" stroke-linecap="round" stroke-linejoin="round" stroke-width="2.5"></path></svg>
                </a>
              </div>
            </div>
          </article>`;
      }).join('');
    }

    if (allGrid) {
      allGrid.innerHTML = HenryData.rooms.map(r => {
        const href = `room-detail.html?room=${encodeURIComponent(r.id)}`;
        const badge = r.view || getTypeTitle(r.type);
        return `
          <div class="bg-white rounded-xl overflow-hidden border border-stone-200 shadow-sm hover:shadow-md transition-shadow flex flex-col">
            <a href="${href}" class="relative h-48 w-full overflow-hidden block">
              <img alt="${escHtml(r.name)}" class="w-full h-full object-cover" src="assets/images/${escHtml(r.image || 'photo-02.jpg')}">
              <div class="absolute top-3 left-3 px-2 py-0.5 bg-black/60 backdrop-blur-md rounded text-[10px] font-bold text-white uppercase tracking-wider">${escHtml(badge)}</div>
            </a>
            <div class="p-4 flex-1 flex flex-col justify-between">
              <div>
                <div class="flex justify-between items-start mb-1">
                  <h4 class="font-serif font-bold text-brand-brownDark"><a href="${href}" class="hover:text-brand-goldAccent transition-colors">${escHtml(r.name)}</a></h4>
                </div>
                <p class="text-xs text-stone-500 mb-3">${escHtml(getTypeTitle(r.type))} · ${Number(r.guests) || 1} Khách · ${Number(r.area) || 0}m² · ${escHtml(r.bed)}</p>
              </div>
              <div class="flex items-center justify-between pt-2 border-t border-stone-100">
                <div>
                  <span class="text-sm font-bold text-brand-coral">${escHtml(money(r.price))}</span>
                  <span class="text-[10px] text-stone-400">/đêm</span>
                </div>
                <a href="${href}" class="text-xs font-semibold text-brand-brownDark hover:text-brand-goldAccent underline">Đặt ngay</a>
              </div>
            </div>
          </div>`;
      }).join('');
    }
  }

  function initAuthPages() {
    const loginForm = document.getElementById('login-form');
    if (loginForm && loginForm.dataset.boundLive !== '1') {
      loginForm.dataset.boundLive = '1';
      const pwdInput = document.getElementById('login-password');
      if (pwdInput) pwdInput.setAttribute('minlength', '6');

      const note = document.querySelector('.auth-note');
      if (note) {
        note.innerHTML = 'Tài khoản mẫu có sẵn trong CSDL: <b>quochuy@example.com</b> / Mật khẩu: <b>123456</b>';
      }

      const loginParams = new URLSearchParams(location.search);
      const regEmail = loginParams.get('email');
      if (regEmail && loginForm.elements.email) {
        loginForm.elements.email.value = regEmail;
      }
      if (loginParams.get('registered') === '1') {
        const msg = document.getElementById('auth-message');
        if (msg) {
          msg.hidden = false;
          msg.style.color = '#15803d';
          msg.textContent = 'Đăng ký tài khoản thành công! Vui lòng đăng nhập lại bằng tài khoản vừa tạo.';
        }
        loginForm.elements.password?.focus();
      }

      loginForm.addEventListener('submit', async (e) => {
        e.preventDefault();
        e.stopImmediatePropagation();
        const email = loginForm.elements.email.value.trim();
        const password = loginForm.elements.password.value;
        const msg = document.getElementById('auth-message');
        msg.hidden = false;
        msg.textContent = 'Đang xác thực tài khoản...';

        const res = await postJson('/api/auth/login', { email, password });
        if (!res.success) {
          msg.style.color = '#ba0036';
          msg.textContent = res.message || 'Đăng nhập thất bại.';
          return;
        }
        try { localStorage.setItem('henry-logged-in', '1'); } catch {}
        msg.style.color = '#15803d';
        msg.innerHTML = `${escHtml(res.message || 'Đăng nhập thành công!')} Đang chuyển đến <a class="text-link" href="profile.html">Hồ sơ của bạn</a>...`;
        setTimeout(() => { location.href = 'profile.html'; }, 600);
      }, true);
    }

    const registerForm = document.getElementById('register-form');
    if (registerForm && registerForm.dataset.boundLive !== '1') {
      registerForm.dataset.boundLive = '1';
      const pwdInput = document.getElementById('register-password');
      if (pwdInput) pwdInput.setAttribute('minlength', '6');
      const help = document.getElementById('password-help');
      if (help) help.textContent = 'Ít nhất 6 ký tự.';

      let phoneField = registerForm.querySelector('input[name="phone"]');
      if (!phoneField) {
        const emailLabel = registerForm.querySelector('input[name="email"]')?.closest('label');
        if (emailLabel) {
          const phoneLabel = document.createElement('label');
          phoneLabel.className = 'field';
          phoneLabel.innerHTML = 'Số điện thoại<input name="phone" type="tel" placeholder="0912 345 678" required>';
          emailLabel.after(phoneLabel);
        }
      }

      registerForm.addEventListener('submit', async (e) => {
        e.preventDefault();
        e.stopImmediatePropagation();
        const confirm = registerForm.elements.confirm;
        confirm.setCustomValidity(confirm.value !== registerForm.elements.password.value ? 'Mật khẩu xác nhận chưa khớp.' : '');
        if (!registerForm.reportValidity()) return;

        const payload = {
          fullName: registerForm.elements.name.value.trim(),
          email: registerForm.elements.email.value.trim(),
          phone: registerForm.elements.phone ? registerForm.elements.phone.value.trim() : '',
          password: registerForm.elements.password.value
        };
        const msg = document.getElementById('auth-message');
        msg.hidden = false;
        msg.textContent = 'Đang tạo tài khoản trên CSDL...';

        const res = await postJson('/api/auth/register', payload);
        if (!res.success) {
          msg.style.color = '#ba0036';
          msg.textContent = res.message || 'Đăng ký thất bại.';
          return;
        }
        try {
          localStorage.removeItem('henry-logged-in');
          localStorage.removeItem('henry-user');
        } catch {}
        document.cookie = 'HenryUserId=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT';
        msg.style.color = '#15803d';
        msg.innerHTML = `${escHtml(res.message || 'Đăng ký tài khoản thành công! Vui lòng đăng nhập lại bằng tài khoản vừa tạo.')} Đang chuyển đến <a class="text-link" href="login.html">trang Đăng nhập</a>...`;
        const nextUrl = `login.html?registered=1&email=${encodeURIComponent(res.email || payload.email)}`;
        setTimeout(() => { location.href = nextUrl; }, 900);
      }, true);
    }
  }

  function initRoomDetailPage() {
    if (!location.pathname.endsWith('room-detail.html') && !location.pathname.toLowerCase().includes('/rooms/detail')) return;
    if (typeof HenryData === 'undefined' || !HenryData.rooms.length) return;

    const params = new URLSearchParams(location.search);
    const roomCode = params.get('room') || '42';
    const room = HenryData.rooms.find(r => r.id === roomCode) || HenryData.rooms[0];
    if (!room) return;

    document.title = `${room.name} | HENRY homestay`;
    const h1 = document.querySelector('h1');
    if (h1) h1.textContent = `${room.name} — ${room.view}`;

    const heroImg = document.querySelector('[data-purpose="hero-gallery"] img') || document.querySelector('.md\\:col-span-2 img');
    if (heroImg) {
      heroImg.src = `assets/images/${room.image || 'photo-02.jpg'}`;
      heroImg.alt = room.name;
    }

    const subH2 = document.querySelector('.lg\\:col-span-7 h2');
    if (subH2) subH2.textContent = `Không gian nghỉ dưỡng ${room.name}`;
    const subP = subH2 ? subH2.nextElementSibling : null;
    if (subP) {
      subP.innerHTML = `Tiếp đón bởi <span class="font-body-md-bold text-on-surface">HENRY Homestay</span> • Tối đa ${Number(room.guests) || 1} khách • ${escHtml(room.bed)} • ${Number(room.area) || 0} m²`;
    }

    // Update room description and amenities dynamically to replace static placeholder copy
    const leftCol = document.querySelector('.lg\\:col-span-7');
    if (leftCol) {
      const descHeading = [...leftCol.querySelectorAll('h3')].find(el => el.textContent.trim() === 'Về không gian này');
      const descBox = descHeading?.parentElement;
      if (descBox) {
        const summaryText = room.description
          ? room.description
          : `${room.name} mang đến không gian nghỉ dưỡng tinh tế tại HENRY Homestay với ${room.view}, diện tích ${room.area} m², trang bị ${room.bed}.`;
        const extraText = `Sức chứa tối đa ${room.guests} khách${room.pets ? ' (chào đón thú cưng)' : ' (không áp dụng thú cưng)'}. Quy trình nhận phòng từ 14:00 và trả phòng trước 12:00.`;
        const ps = descBox.querySelectorAll('p');
        if (ps[0]) ps[0].textContent = summaryText;
        if (ps[1]) ps[1].textContent = extraText;
      }

      const amenHeading = [...leftCol.querySelectorAll('h3')].find(el => el.textContent.trim() === 'Tiện nghi chỗ ở');
      const amenGrid = amenHeading?.nextElementSibling;
      if (amenGrid && Array.isArray(room.amenityNames) && room.amenityNames.length) {
        amenGrid.innerHTML = room.amenityNames.map(name => `
          <div class="flex items-center gap-space-sm p-space-sm rounded-xl bg-surface-container-lowest shadow-sm">
            <span class="material-symbols-outlined text-on-surface text-[24px]">check_circle</span>
            <span class="font-body-md text-on-surface">${escHtml(name)}</span>
          </div>`).join('');
      }
    }

    const totalEl = document.getElementById('booking-total');
    const nightsEl = document.getElementById('booking-nights');
    if (totalEl) {
      totalEl.dataset.nightly = String(room.price);
      totalEl.textContent = money(room.price * 2);
      if (nightsEl) nightsEl.textContent = 'cho 2 đêm';
    }

    // Pre-fill dates if in URL
    const form = document.getElementById('search-form');
    if (form) {
      let ciInput = form.querySelector('input[name="checkin"]');
      let coInput = form.querySelector('input[name="checkout"]');
      if (!ciInput) {
        ciInput = document.createElement('input');
        ciInput.type = 'hidden';
        ciInput.name = 'checkin';
        form.appendChild(ciInput);
      }
      if (!coInput) {
        coInput = document.createElement('input');
        coInput.type = 'hidden';
        coInput.name = 'checkout';
        form.appendChild(coInput);
      }

      const today = new Date();
      const iso = d => d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0');
      const defIn = params.get('checkin') || iso(new Date(today.getFullYear(), today.getMonth(), today.getDate() + 1));
      const defOut = params.get('checkout') || iso(new Date(today.getFullYear(), today.getMonth(), today.getDate() + 3));

      if (!ciInput.value) ciInput.value = defIn;
      if (!coInput.value) coInput.value = defOut;

      const updatePriceDisplay = () => {
        const a = ciInput.value || defIn;
        const b = coInput.value || defOut;
        const n = Math.max(1, Math.round((new Date(b + 'T12:00:00') - new Date(a + 'T12:00:00')) / 86400000));
        if (totalEl) totalEl.textContent = money(room.price * n);
        if (nightsEl) nightsEl.textContent = `cho ${n} đêm`;
      };
      document.addEventListener('henry-search', updatePriceDisplay);
      setTimeout(updatePriceDisplay, 150);

      // Override openBookingModal: block if not logged in, otherwise go to booking-detail.html
      window.openBookingModal = function () {
        if (!isUserAuthenticated()) {
          showAuthRequiredModal();
          return;
        }
        const a = ciInput.value || defIn;
        const b = coInput.value || defOut;
        const getCnt = (type, defVal) => {
          const el = document.querySelector(`[data-count="${type}"]`);
          return el ? (parseInt(el.textContent, 10) || 0) : defVal;
        };
        const q = new URLSearchParams({
          room: room.id,
          checkin: a,
          checkout: b,
          adults: String(Math.max(1, getCnt('adults', 2))),
          children: String(getCnt('children', 0)),
          infants: String(getCnt('infants', 0)),
          pets: String(getCnt('pets', 0)),
          mode: 'checkout'
        });
        location.href = 'booking-detail.html?' + q.toString();
      };
      window.proceedToVietQR = window.openBookingModal;
    }
  }

  function initBookingDetailPage() {
    if (document.body.dataset.page !== 'booking') return;
    if (typeof HenryData === 'undefined') return;

    if (!isUserAuthenticated()) {
      showAuthRequiredModal();
    }

    const params = new URLSearchParams(location.search);
    const codeParam = params.get('code');
    const roomParam = params.get('room');
    const isCheckout = params.get('mode') === 'checkout' || !!roomParam;

    const existingBooking = codeParam
      ? (HenryData.userBookings || []).find(b => b.bookingCode.toLowerCase() === codeParam.toLowerCase()) || HenryData.activeBooking
      : (!isCheckout ? HenryData.activeBooking : null);

    // Pre-fill logged-in account details in #guest-account
    const u = HenryData.currentUser;
    const guestAccDl = document.getElementById('guest-account');
    const accCccdInput = document.getElementById('account-cccd');
    if (guestAccDl && u) {
      const dds = guestAccDl.querySelectorAll('dd');
      if (dds.length >= 4) {
        dds[0].textContent = u.fullName || 'Khách hàng';
        dds[1].textContent = u.dateOfBirth ? fmtDateVi(u.dateOfBirth) : 'Chưa cung cấp';
        dds[2].textContent = u.email || '';
        dds[3].textContent = u.phone || 'Chưa cung cấp';
      }
    }
    if (accCccdInput) {
      if (existingBooking && !isCheckout) {
        accCccdInput.value = existingBooking.customerCccd || (u && u.cccd) || '';
        accCccdInput.readOnly = true;
      } else {
        accCccdInput.value = (u && u.cccd) || '';
        accCccdInput.readOnly = false;
      }
    }
    if (existingBooking && !isCheckout) {
      const targetPayOpt = existingBooking.paymentOption === 'DEPOSIT' ? 'deposit' : 'full';
      document.querySelectorAll('[name=pay-method]').forEach(r => {
        if (r.value === targetPayOpt) r.checked = true;
        r.disabled = true;
      });
    }

    let activeHoldBooking = (existingBooking && !isCheckout && existingBooking.status === 'PENDING_PAYMENT')
      ? {
          id: existingBooking.id,
          bookingCode: existingBooking.bookingCode,
          status: existingBooking.status,
          statusDisplay: existingBooking.statusDisplay,
          expiresAt: existingBooking.expiresAt || null,
          payNow: existingBooking.paymentOption === 'DEPOSIT' && existingBooking.depositAmount > 0
            ? existingBooking.depositAmount
            : existingBooking.totalAmount,
          payOpt: existingBooking.paymentOption || 'FULL'
        }
      : null;

    let countdownTimer = null;
    const paymentDialog = document.getElementById('payment-dialog');
    const clearCountdown = () => {
      if (countdownTimer) {
        clearInterval(countdownTimer);
        countdownTimer = null;
      }
    };
    paymentDialog?.addEventListener('close', clearCountdown);

    const startPaymentCountdown = (expiresAtIso) => {
      clearCountdown();
      const countdownEl = document.getElementById('pay-countdown');
      const confirmButton = document.getElementById('confirm-payment');
      const deadline = expiresAtIso ? new Date(expiresAtIso).getTime() : (Date.now() + 15 * 60 * 1000);
      const safeDeadline = Number.isFinite(deadline) ? deadline : (Date.now() + 15 * 60 * 1000);

      const tick = () => {
        const diffSec = Math.max(0, Math.floor((safeDeadline - Date.now()) / 1000));
        const mins = String(Math.floor(diffSec / 60)).padStart(2, '0');
        const secs = String(diffSec % 60).padStart(2, '0');
        if (countdownEl) {
          countdownEl.textContent = diffSec > 0 ? `${mins}:${secs}` : '00:00 (đã hết hạn)';
        }
        if (diffSec <= 0) {
          clearCountdown();
          if (confirmButton) {
            confirmButton.disabled = true;
            confirmButton.textContent = 'Đã hết thời gian thanh toán';
          }
          activeHoldBooking = null;
          Henry.toast('Đã hết thời gian 15 phút thanh toán. Phòng đã được mở lại, vui lòng đặt lại nếu cần.');
        }
      };

      if (confirmButton) {
        confirmButton.disabled = false;
        confirmButton.textContent = 'Xác nhận thanh toán';
      }
      tick();
      countdownTimer = setInterval(tick, 1000);
    };

    const today = new Date();
    const iso = d => d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0');

    let room = HenryData.rooms.find(r => r.id === (roomParam || (existingBooking && existingBooking.roomCode) || '42')) || HenryData.rooms[0];
    let checkin = params.get('checkin') || (existingBooking ? existingBooking.checkInDate : iso(new Date(today.getFullYear(), today.getMonth(), today.getDate() + 1)));
    let checkout = params.get('checkout') || (existingBooking ? existingBooking.checkOutDate : iso(new Date(today.getFullYear(), today.getMonth(), today.getDate() + 3)));
    let adults = Number(params.get('adults') || (existingBooking ? existingBooking.adults : 2)) || 2;
    let children = Number(params.get('children') || (existingBooking ? existingBooking.children : 0)) || 0;
    let infants = Number(params.get('infants') || (existingBooking ? existingBooking.infants : 0)) || 0;
    let pets = Number(params.get('pets') || (existingBooking ? existingBooking.pets : 0)) || 0;
    let nights = Math.max(1, Math.round((new Date(checkout + 'T12:00:00') - new Date(checkin + 'T12:00:00')) / 86400000));
    let nightlyPrice = existingBooking && !isCheckout ? existingBooking.pricePerNight : (room ? room.price : 1190000);
    let totalCost = existingBooking && !isCheckout ? existingBooking.totalAmount : (nights * nightlyPrice);

    // Update UI elements on booking-detail.html
    const statusBadge = document.querySelector('.booking-heading .status');
    const codeStrong = document.querySelector('[data-booking-id]');
    if (existingBooking && !isCheckout) {
      if (codeStrong) codeStrong.textContent = existingBooking.bookingCode;
      if (statusBadge) {
        const meta = getStatusMeta(existingBooking.status, existingBooking.statusDisplay);
        statusBadge.textContent = meta.label;
        statusBadge.className = 'status' + (meta.cls ? ' ' + meta.cls : '');
      }
    } else {
      if (codeStrong) codeStrong.textContent = 'Đơn mới (Chờ xác nhận)';
      if (statusBadge) {
        statusBadge.textContent = 'Đang đặt phòng';
        statusBadge.className = 'status status-confirmed';
      }
    }

    const tripImg = document.querySelector('.trip-room img');
    const tripTitle = document.querySelector('.trip-room h2');
    const tripMeta = document.querySelector('.trip-room h2 + p');
    const tripLink = document.querySelector('.trip-room a.btn-link');
    if (room) {
      if (tripImg) { tripImg.src = `assets/images/${room.image || 'photo-03.jpg'}`; tripImg.alt = room.name; }
      if (tripTitle) tripTitle.textContent = room.name;
      if (tripMeta) tripMeta.textContent = `${room.view} · ${room.area} m² · ${room.bed}`;
      if (tripLink) tripLink.href = `room-detail.html?room=${encodeURIComponent(room.id)}`;
    }

    const factDds = document.querySelectorAll('.trip-facts dd');
    if (factDds.length >= 3) {
      factDds[0].innerHTML = `${escHtml(fmtDateVi(checkin))}<small>Từ 14:00</small>`;
      factDds[1].innerHTML = `${escHtml(fmtDateVi(checkout))}<small>Trước 12:00</small>`;
      factDds[2].innerHTML = `${nights} đêm · ${adults + children} khách${infants ? ' · ' + infants + ' em bé' : ''}${pets ? ' · ' + pets + ' thú cưng' : ''}<small>1 phòng</small>`;
    }

    if (existingBooking && !isCheckout && existingBooking.status === 'CANCELLED') {
      const tripPanel = document.querySelector('.booking-layout .stack section.panel');
      if (tripPanel && !document.getElementById('booking-detail-refund-box')) {
        const rInfo = getCancelRefundInfo(existingBooking);
        const refundBox = document.createElement('div');
        refundBox.id = 'booking-detail-refund-box';
        refundBox.className = `booking-detail-refund-box ${rInfo.boxCls}`;
        refundBox.innerHTML = `
          <div class="booking-detail-refund-head">
            <strong style="font-size:13px;">Tình trạng hoàn tiền:</strong>
            <span class="refund-pill ${escHtml(rInfo.badgeCls)}">${escHtml(rInfo.badgeLabel)}</span>
          </div>
          <p class="booking-detail-refund-note">${escHtml(rInfo.detailNote)}</p>`;
        tripPanel.appendChild(refundBox);
      }
    }

    // Update receipt lines
    const receiptSub = document.querySelector('.receipt > p.small.muted');
    if (receiptSub) receiptSub.textContent = `${nights} đêm · 1 phòng · ${adults + children} khách`;
    const receiptLineDt = document.querySelector('.receipt-lines dt');
    if (receiptLineDt) receiptLineDt.textContent = `${money(nightlyPrice)} × ${nights} đêm`;

    const pay = HenryData.payment;
    if (pay) {
      const qrImg = document.getElementById('pay-qr');
      if (qrImg && pay.qr) {
        let qrSrc = pay.qr;
        if (!qrSrc.startsWith('/') && !qrSrc.startsWith('http')) qrSrc = '/' + qrSrc;
        qrImg.src = qrSrc;
        qrImg.onerror = function () {
          if (!this.dataset.fallback) {
            this.dataset.fallback = '1';
            this.src = '/assets/images/payment-qr.svg';
          }
        };
      }
      const receiverEl = document.getElementById('pay-receiver');
      if (receiverEl) receiverEl.textContent = pay.receiver || '';
      const accountEl = document.getElementById('pay-account');
      if (accountEl) accountEl.textContent = pay.account || '';
      const bankEl = document.getElementById('pay-bank');
      if (bankEl) bankEl.textContent = pay.bank || '';
      const phone = document.getElementById('pay-phone');
      if (phone && pay.phone) {
        phone.textContent = pay.phone;
        phone.href = 'tel:' + pay.phone.replace(/\D/g, '');
      }
    }

    const rate = HenryData.payment ? (HenryData.payment.depositRate || 30) : 30;
    const renderCosts = () => {
      const mRadio = document.querySelector('[name=pay-method]:checked');
      const mVal = mRadio ? mRadio.value : 'full';
      const nowPay = mVal === 'deposit' ? Math.ceil(totalCost * rate / 100) : totalCost;
      const remPay = Math.max(0, totalCost - nowPay);

      document.querySelectorAll('[data-cost="room"]').forEach(el => el.textContent = money(totalCost));
      document.querySelectorAll('[data-cost="total"]').forEach(el => el.textContent = money(totalCost));

      const paidEl = document.querySelector('[data-cost="paid"]');
      const remEl = document.querySelector('[data-cost="remaining"]');
      const payAmtEl = document.getElementById('pay-amount');
      const openPayBtn = document.querySelector('[data-open-dialog="payment-dialog"]');

      if (existingBooking && !isCheckout) {
        if (paidEl) {
          paidEl.textContent = money(existingBooking.paidAmount);
          const lbl = paidEl.parentElement?.querySelector('span.muted');
          if (lbl) lbl.textContent = 'Đã thanh toán';
        }
        if (remEl) {
          remEl.textContent = money(existingBooking.remainingAmount);
          const lbl = remEl.parentElement?.querySelector('span.muted');
          if (lbl) lbl.textContent = 'Còn lại (cần thanh toán)';
        }
        if (payAmtEl) {
          payAmtEl.textContent = money(existingBooking.remainingAmount > 0 ? existingBooking.remainingAmount : existingBooking.totalAmount);
        }
        if (openPayBtn) {
          if (existingBooking.status === 'CANCELLED') {
            openPayBtn.textContent = 'Đơn đã bị hủy';
            openPayBtn.disabled = true;
          } else if (existingBooking.status === 'COMPLETED' || existingBooking.remainingAmount <= 0) {
            openPayBtn.textContent = `Đã thanh toán đủ (${money(existingBooking.totalAmount)})`;
            openPayBtn.disabled = true;
          } else if (existingBooking.status === 'PENDING_PAYMENT') {
            const needPay = existingBooking.paymentOption === 'DEPOSIT' && existingBooking.depositAmount > 0
              ? existingBooking.depositAmount
              : existingBooking.totalAmount;
            if (payAmtEl) payAmtEl.textContent = money(needPay);
            openPayBtn.textContent = 'Tiếp tục thanh toán';
            openPayBtn.disabled = false;
          } else if (existingBooking.status === 'WAITING_CONFIRMATION' || existingBooking.hasPendingPayment) {
            openPayBtn.textContent = 'Đang chờ xác nhận thanh toán';
            openPayBtn.disabled = true;
          } else {
            openPayBtn.textContent = `Thanh toán số tiền còn lại (${money(existingBooking.remainingAmount)})`;
            openPayBtn.disabled = false;
          }
        }
      } else {
        if (paidEl) {
          paidEl.textContent = money(nowPay);
          const lbl = paidEl.parentElement?.querySelector('span.muted');
          if (lbl) lbl.textContent = 'Thanh toán ngay';
        }
        if (remEl) {
          remEl.textContent = money(remPay);
          const lbl = remEl.parentElement?.querySelector('span.muted');
          if (lbl) lbl.textContent = 'Còn lại (thanh toán khi nhận phòng)';
        }
        if (payAmtEl) {
          payAmtEl.textContent = money(nowPay);
        }
        if (openPayBtn) {
          openPayBtn.textContent = 'Bắt đầu thanh toán';
          openPayBtn.disabled = false;
        }
      }
    };
    window.HenryLive.renderBookingCosts = renderCosts;
    document.querySelectorAll('[name=pay-method]').forEach(r => r.addEventListener('change', renderCosts));
    renderCosts();

    const validateAndCollectGuestInfo = () => {
      const isOther = document.querySelector('[name=guest-source]:checked')?.value === 'other';
      let gName = u ? u.fullName : 'Khách trải nghiệm';
      let gEmail = u ? u.email : 'khach@henry.example';
      let gPhone = u ? u.phone : '0912345678';
      let gCccd = (accCccdInput?.value || '').replace(/[\s.-]/g, '');
      let gDob = u ? u.dateOfBirth : null;

      if (isOther) {
        const otherWrap = document.getElementById('guest-other');
        gName = otherWrap.querySelector('[name=guestName]')?.value.trim() || '';
        gEmail = otherWrap.querySelector('[name=guestEmail]')?.value.trim() || '';
        gPhone = otherWrap.querySelector('[name=guestPhone]')?.value.trim() || '';
        const otherCccdInput = otherWrap.querySelector('[name=guestCitizenId]');
        gCccd = (otherCccdInput?.value || '').replace(/[\s.-]/g, '');
        const d = otherWrap.querySelector('[name=dobDay]')?.value;
        const m = otherWrap.querySelector('[name=dobMonth]')?.value;
        const y = otherWrap.querySelector('[name=dobYear]')?.value;
        if (y && m && d) gDob = `${y}-${String(m).padStart(2, '0')}-${String(d).padStart(2, '0')}`;

        if (!gName || !gEmail || !gPhone) {
          Henry.toast('Vui lòng nhập đầy đủ Họ tên, Email và Số điện thoại khách lưu trú.');
          return null;
        }
        if (!/^\d{12}$/.test(gCccd)) {
          otherCccdInput?.focus();
          Henry.toast('Vui lòng nhập đầy đủ số căn cước công dân hợp lệ (12 chữ số) trước khi thanh toán.');
          return null;
        }
      } else if (!/^\d{12}$/.test(gCccd)) {
        accCccdInput?.focus();
        Henry.toast('Vui lòng nhập số căn cước công dân hợp lệ (12 chữ số) trước khi thanh toán.');
        return null;
      }

      return { gName, gEmail, gPhone, gCccd, gDob };
    };

    // Intercept "Bắt đầu thanh toán" to validate CCCD, lock room in DB (PENDING_PAYMENT) & start 15m countdown
    const openPayBtn = document.querySelector('[data-open-dialog="payment-dialog"]');
    if (openPayBtn && openPayBtn.dataset.boundLive !== '1') {
      openPayBtn.dataset.boundLive = '1';
      openPayBtn.addEventListener('click', async (e) => {
        e.preventDefault();
        e.stopImmediatePropagation();

        if (!isUserAuthenticated()) {
          showAuthRequiredModal();
          return;
        }

        if (existingBooking && !isCheckout) {
          if (existingBooking.status === 'PENDING_PAYMENT') {
            const needPay = existingBooking.paymentOption === 'DEPOSIT' && existingBooking.depositAmount > 0
              ? existingBooking.depositAmount
              : existingBooking.totalAmount;
            const payAmtEl = document.getElementById('pay-amount');
            if (payAmtEl) payAmtEl.textContent = money(needPay);
            activeHoldBooking = {
              id: existingBooking.id,
              bookingCode: existingBooking.bookingCode,
              status: existingBooking.status,
              statusDisplay: existingBooking.statusDisplay,
              expiresAt: existingBooking.expiresAt || null,
              payNow: needPay,
              payOpt: existingBooking.paymentOption || 'FULL'
            };
            startPaymentCountdown(existingBooking.expiresAt);
            paymentDialog?.showModal();
            return;
          }

          renderCosts();
          startPaymentCountdown(null);
          paymentDialog?.showModal();
          return;
        }

        const guest = validateAndCollectGuestInfo();
        if (!guest) return;

        const payOpt = document.querySelector('[name=pay-method]:checked')?.value === 'deposit' ? 'DEPOSIT' : 'FULL';

        if (activeHoldBooking &&
            activeHoldBooking.payOpt === payOpt &&
            (!activeHoldBooking.expiresAt || new Date(activeHoldBooking.expiresAt).getTime() > Date.now())) {
          const payAmtEl = document.getElementById('pay-amount');
          if (payAmtEl) payAmtEl.textContent = money(activeHoldBooking.payNow);
          startPaymentCountdown(activeHoldBooking.expiresAt);
          paymentDialog?.showModal();
          return;
        }

        openPayBtn.disabled = true;
        openPayBtn.textContent = 'Đang giữ phòng chờ thanh toán...';
        let res;
        try {
          res = await postJson('/api/bookings/start-payment', {
            roomCode: room ? room.id : '42',
            checkInDate: checkin,
            checkOutDate: checkout,
            adults,
            children,
            infants,
            pets,
            guestName: guest.gName,
            guestPhone: guest.gPhone,
            guestEmail: guest.gEmail,
            guestCccd: guest.gCccd,
            guestDob: guest.gDob,
            paymentOption: payOpt
          });
        } finally {
          openPayBtn.disabled = false;
          openPayBtn.textContent = 'Bắt đầu thanh toán';
        }

        if (!res || !res.success || !res.booking) {
          if (res && res.requireAuth) {
            showAuthRequiredModal();
            return;
          }
          Henry.toast((res && res.message) || 'Không thể giữ phòng để thanh toán.');
          return;
        }

        activeHoldBooking = { ...res.booking, payOpt };
        if (codeStrong) codeStrong.textContent = res.booking.bookingCode;
        if (statusBadge) {
          const meta = getStatusMeta(res.booking.status || 'PENDING_PAYMENT', res.booking.statusDisplay);
          statusBadge.textContent = meta.label;
          statusBadge.className = 'status' + (meta.cls ? ' ' + meta.cls : '');
        }
        const payAmtEl = document.getElementById('pay-amount');
        if (payAmtEl) payAmtEl.textContent = money(res.booking.payNow);
        if (accCccdInput) accCccdInput.readOnly = true;

        startPaymentCountdown(res.booking.expiresAt);
        paymentDialog?.showModal();
      }, true);
    }

    // Handle Confirm Payment button -> Confirm customer transfer (WAITING_CONFIRMATION) or pay remaining balance
    const confirmBtn = document.getElementById('confirm-payment');
    if (confirmBtn && confirmBtn.dataset.boundLive !== '1') {
      confirmBtn.dataset.boundLive = '1';
      confirmBtn.addEventListener('click', async (e) => {
        e.preventDefault();
        e.stopImmediatePropagation();

        if (!isUserAuthenticated()) {
          paymentDialog?.close();
          showAuthRequiredModal();
          return;
        }

        if (activeHoldBooking) {
          confirmBtn.disabled = true;
          confirmBtn.textContent = 'Đang gửi xác nhận thanh toán...';
          let res;
          try {
            res = await postJson('/api/bookings/confirm-transfer', { bookingId: activeHoldBooking.id });
          } finally {
            confirmBtn.disabled = false;
            confirmBtn.textContent = 'Xác nhận thanh toán';
          }

          clearCountdown();
          paymentDialog?.close();

          if (!res || !res.success) {
            if (res && res.requireAuth) {
              showAuthRequiredModal();
              return;
            }
            Henry.toast((res && res.message) || 'Không thể xác nhận thanh toán.');
            return;
          }

          if (statusBadge && res.booking) {
            const meta = getStatusMeta(res.booking.status || 'WAITING_CONFIRMATION', res.booking.statusDisplay);
            statusBadge.textContent = meta.label;
            statusBadge.className = 'status' + (meta.cls ? ' ' + meta.cls : '');
          }
          if (openPayBtn) {
            openPayBtn.textContent = 'Đang chờ xác nhận thanh toán';
            openPayBtn.disabled = true;
          }
          activeHoldBooking = null;
          Henry.toast(res.message || 'Đã gửi xác nhận thanh toán! Đơn đang ở trạng thái Chờ xác nhận.');
          setTimeout(() => {
            location.href = 'profile.html#bookings';
          }, 700);
          return;
        }

        if (existingBooking && !isCheckout) {
          if (existingBooking.hasPendingPayment || existingBooking.status === 'WAITING_CONFIRMATION') {
            paymentDialog?.close();
            Henry.toast('Đơn đặt phòng này đang có giao dịch chờ xác nhận.');
            return;
          }

          confirmBtn.disabled = true;
          confirmBtn.textContent = 'Đang gửi yêu cầu thanh toán...';
          let res;
          try {
            res = await postJson('/api/bookings/pay-remaining', { bookingId: existingBooking.id });
          } finally {
            confirmBtn.disabled = false;
            confirmBtn.textContent = 'Xác nhận thanh toán';
          }
          clearCountdown();
          paymentDialog?.close();

          if (!res || !res.success) {
            if (res && res.requireAuth) {
              showAuthRequiredModal();
              return;
            }
            Henry.toast((res && res.message) || 'Không thể gửi yêu cầu thanh toán.');
            return;
          }

          if (openPayBtn) {
            openPayBtn.textContent = 'Đang chờ xác nhận thanh toán';
            openPayBtn.disabled = true;
          }
          Henry.toast(res.message || 'Đã ghi nhận yêu cầu thanh toán phần còn lại.');
          setTimeout(() => location.href = 'profile.html#bookings', 900);
          return;
        }

        // Fallback safety if called directly without activeHoldBooking
        const guest = validateAndCollectGuestInfo();
        if (!guest) return;
        const payOpt = document.querySelector('[name=pay-method]:checked')?.value === 'deposit' ? 'DEPOSIT' : 'FULL';
        confirmBtn.disabled = true;
        confirmBtn.textContent = 'Đang xử lý đặt phòng...';

        let res;
        try {
          res = await postJson('/api/bookings/create', {
            roomCode: room ? room.id : '42',
            checkInDate: checkin,
            checkOutDate: checkout,
            adults,
            children,
            infants,
            pets,
            guestName: guest.gName,
            guestPhone: guest.gPhone,
            guestEmail: guest.gEmail,
            guestCccd: guest.gCccd,
            guestDob: guest.gDob,
            paymentOption: payOpt
          });
        } finally {
          confirmBtn.disabled = false;
          confirmBtn.textContent = 'Xác nhận thanh toán';
        }

        clearCountdown();
        paymentDialog?.close();

        if (!res || !res.success) {
          if (res && res.requireAuth) {
            showAuthRequiredModal();
            return;
          }
          Henry.toast((res && res.message) || 'Không thể đặt phòng.');
          return;
        }

        Henry.toast(res.message);
        setTimeout(() => {
          location.href = 'profile.html#bookings';
        }, 700);
      }, true);
    }

    // Add Cancel Booking button if viewing an active existing booking (not CHECKED_IN)
    if (existingBooking && !isCheckout && existingBooking.status !== 'CANCELLED' && existingBooking.status !== 'COMPLETED' && existingBooking.status !== 'CHECKED_IN') {
      const receiptAside = document.querySelector('aside.receipt');
      if (receiptAside && !document.getElementById('cancel-booking-btn')) {
        const cancelBtn = document.createElement('button');
        cancelBtn.type = 'button';
        cancelBtn.id = 'cancel-booking-btn';
        cancelBtn.className = 'btn full';
        cancelBtn.style.marginTop = '10px';
        cancelBtn.style.borderColor = '#ba0036';
        cancelBtn.style.color = '#ba0036';
        cancelBtn.textContent = 'Hủy đơn đặt phòng này';
        cancelBtn.addEventListener('click', async () => {
          if (!confirm(`Bạn có chắc chắn muốn hủy đơn đặt phòng ${existingBooking.bookingCode}?`)) return;
          const res = await postJson('/api/bookings/cancel', { bookingId: existingBooking.id });
          Henry.toast(res.message || 'Không thể hủy đơn đặt phòng.');
          if (res.success) {
            setTimeout(() => location.reload(), 900);
          }
        });
        receiptAside.appendChild(cancelBtn);
      }
    }
  }

  function initProfilePage() {
    if (document.body.dataset.page !== 'profile') return;
    if (typeof HenryData === 'undefined') return;

    const u = isUserAuthenticated() ? HenryData.currentUser : null;
    const f = document.getElementById('profile-form');
    if (!u) {
      const sumName = document.getElementById('summary-name');
      if (sumName) sumName.textContent = 'Chưa đăng nhập';
      const emailP = document.querySelector('.profile-summary p');
      if (emailP) emailP.textContent = 'Vui lòng đăng nhập tài khoản';
      const statusSpan = document.querySelector('.profile-summary .status');
      if (statusSpan) statusSpan.textContent = 'Khách';
      document.querySelectorAll('.profile-avatar').forEach(el => el.textContent = '?');
      if (f) {
        if (f.elements.name) f.elements.name.value = '';
        if (f.elements.email) f.elements.email.value = '';
      }
      const bookingsPanel = document.getElementById('panel-bookings');
      if (bookingsPanel) {
        bookingsPanel.innerHTML = `<div class="panel"><div class="empty"><h3>Vui lòng đăng nhập để xem đơn đặt phòng</h3><p>Đăng nhập tài khoản HENRY để theo dõi lịch sử đặt phòng của bạn.</p><a class="btn btn-primary" href="login.html">Đăng nhập ngay</a></div></div>`;
      }
      showAuthRequiredModal();
      return;
    }
    if (u && f && f.dataset.boundLive !== '1') {
      f.dataset.boundLive = '1';
      document.getElementById('summary-name').textContent = u.fullName;
      document.querySelectorAll('.profile-summary .profile-avatar, .profile-summary p, .profile-summary .status').forEach(el => el.remove());

      f.elements.name.value = u.fullName || '';
      f.elements.email.value = u.email || '';
      if (f.elements.phone) f.elements.phone.value = u.phone || '';
      if (f.elements.citizenId) f.elements.citizenId.value = u.cccd || '';

      if (u.dateOfBirth) {
        const parts = u.dateOfBirth.slice(0, 10).split('-').map(Number);
        if (parts.length === 3) {
          setTimeout(() => {
            if (f.elements.dobYear) f.elements.dobYear.value = String(parts[0]);
            if (f.elements.dobMonth) f.elements.dobMonth.value = String(parts[1]);
            if (f.elements.dobDay) f.elements.dobDay.value = String(parts[2]);
          }, 50);
        }
      }

      f.addEventListener('submit', async (e) => {
        e.preventDefault();
        e.stopImmediatePropagation();
        let dob = null;
        const y = f.elements.dobYear?.value, m = f.elements.dobMonth?.value, d = f.elements.dobDay?.value;
        if (y && m && d) dob = `${y}-${String(m).padStart(2, '0')}-${String(d).padStart(2, '0')}`;

        const res = await postJson('/api/profile/update', {
          fullName: f.elements.name.value,
          email: f.elements.email.value,
          phone: f.elements.phone.value,
          cccd: f.elements.citizenId.value,
          dateOfBirth: dob
        });
        Henry.toast(res.message || 'Không thể cập nhật hồ sơ.');
        if (res.success) {
          document.getElementById('summary-name').textContent = f.elements.name.value;
          const ep = document.querySelector('.profile-summary p');
          if (ep) ep.textContent = f.elements.email.value;
        }
      }, true);
    }

    const secForm = document.getElementById('security-form');
    if (secForm && secForm.dataset.boundLive !== '1') {
      secForm.dataset.boundLive = '1';
      secForm.elements.password.setAttribute('minlength', '6');
      secForm.addEventListener('submit', async (e) => {
        e.preventDefault();
        e.stopImmediatePropagation();
        if (secForm.elements.confirm.value !== secForm.elements.password.value) {
          secForm.elements.confirm.setCustomValidity('Mật khẩu xác nhận chưa khớp.');
          secForm.reportValidity();
          return;
        }
        const res = await postJson('/api/profile/password', {
          currentPassword: secForm.elements.current.value,
          newPassword: secForm.elements.password.value
        });
        Henry.toast(res.message || 'Không thể đổi mật khẩu.');
        if (res.success) secForm.reset();
      }, true);
    }

    // Render user bookings from database with 6 single-line status filter categories
    const bookingsPanel = document.getElementById('panel-bookings');
    if (bookingsPanel && Array.isArray(HenryData.userBookings)) {
      const list = HenryData.userBookings;
      const filterCategories = [
        { key: 'PENDING_PAYMENT',      label: 'Đang chờ thanh toán' },
        { key: 'WAITING_CONFIRMATION', label: 'Chờ xác nhận' },
        { key: 'CONFIRMED',            label: 'Đã xác nhận' },
        { key: 'CHECKED_IN',           label: 'Đang lưu trú' },
        { key: 'COMPLETED',            label: 'Đã trả phòng' },
        { key: 'CANCELLED',            label: 'Đã hủy phòng' }
      ];

      let activeStatusFilter =
        filterCategories.find(c => list.some(b => b.status === c.key))?.key ||
        filterCategories[0].key;

      const pickDefaultCancelSubFilter = () => {
        const cancelled = list.filter(b => b.status === 'CANCELLED');
        return CANCEL_SUB_CATEGORIES.find(sub =>
          cancelled.some(b => getCancelSubKey(b) === sub.key)
        )?.key || 'WAITING_REFUND';
      };
      let activeCancelSubFilter = pickDefaultCancelSubFilter();

      const openRescheduleModal = (booking) => {
        if (!booking) return;
        const requiredHours = Number(HenryData.payment?.changeCancelHours) || 24;
        const curInIso = String(booking.checkInDate || '').slice(0, 10);
        const curOutIso = String(booking.checkOutDate || '').slice(0, 10);
        const checkIn14h = new Date(curInIso + 'T14:00:00');
        const hoursLeft = (checkIn14h.getTime() - Date.now()) / 3600000;

        let dlg = document.getElementById('reschedule-dialog');
        if (!dlg) {
          dlg = document.createElement('dialog');
          dlg.id = 'reschedule-dialog';
          dlg.className = 'reschedule-dialog';
          dlg.setAttribute('aria-labelledby', 'reschedule-title');
          dlg.addEventListener('click', (e) => {
            if (e.target === dlg) dlg.close();
          });
          document.body.appendChild(dlg);
        }

        if (!Number.isFinite(hoursLeft) || hoursLeft < requiredHours) {
          Henry.toast(`Không được đổi lịch: chỉ được đổi lịch trước ${requiredHours} giờ so với giờ nhận phòng.`);
          dlg.innerHTML = `
            <div class="reschedule-head">
              <h3 id="reschedule-title">Đổi lịch đặt phòng</h3>
              <button type="button" class="reschedule-close" id="reschedule-close-btn" aria-label="Đóng">✕</button>
            </div>
            <p class="reschedule-sub">Mã đơn: <b>${escHtml(booking.bookingCode)}</b> · ${escHtml(booking.roomName)}</p>
            <div class="reschedule-blocked-box">
              <strong>Không được đổi lịch</strong>
              Đơn đặt phòng <b>${escHtml(booking.bookingCode)}</b> có giờ nhận phòng là <b>14:00 ngày ${escHtml(fmtDateVi(booking.checkInDate))}</b>.<br>
              Hệ thống chỉ cho phép đổi lịch <b>trước ${requiredHours} giờ</b> so với giờ nhận phòng, nên đơn này không đủ điều kiện đổi lịch.
            </div>
            <div class="reschedule-actions">
              <button type="button" class="btn btn-primary" id="reschedule-ok">Đã hiểu</button>
            </div>`;
          dlg.querySelector('#reschedule-close-btn')?.addEventListener('click', () => dlg.close());
          dlg.querySelector('#reschedule-ok')?.addEventListener('click', () => dlg.close());
          dlg.showModal();
          return;
        }

        const nowDate = new Date();
        const toIso = (d) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
        const todayIso = toIso(nowDate);
        const tomorrowIso = toIso(new Date(nowDate.getFullYear(), nowDate.getMonth(), nowDate.getDate() + 1));

        dlg.innerHTML = `
          <div class="reschedule-head">
            <h3 id="reschedule-title">Đổi lịch đặt phòng</h3>
            <button type="button" class="reschedule-close" id="reschedule-close-btn" aria-label="Đóng">✕</button>
          </div>
          <p class="reschedule-sub">Mã đơn: <b>${escHtml(booking.bookingCode)}</b> · Có thể đổi trước ${requiredHours}h nhận phòng</p>
          <div class="reschedule-current">
            Phòng: <b>${escHtml(booking.roomName)}</b><br>
            Lịch hiện tại: <b>${escHtml(fmtDateVi(booking.checkInDate))} – ${escHtml(fmtDateVi(booking.checkOutDate))}</b> (${Number(booking.nights) || 1} đêm)
          </div>
          <form id="reschedule-form">
            <div class="reschedule-dates">
              <label class="field">Ngày nhận phòng mới
                <input id="reschedule-checkin" type="date" min="${todayIso}" value="${escHtml(curInIso)}" required>
              </label>
              <label class="field">Ngày trả phòng mới
                <input id="reschedule-checkout" type="date" min="${tomorrowIso}" value="${escHtml(curOutIso)}" required>
              </label>
            </div>
            <div class="reschedule-summary" id="reschedule-preview"></div>
            <p class="reschedule-error" id="reschedule-error" hidden></p>
            <div class="reschedule-actions">
              <button type="button" class="btn" id="reschedule-cancel">Hủy</button>
              <button type="submit" class="btn btn-primary" id="reschedule-submit">Xác nhận đổi lịch</button>
            </div>
          </form>`;

        const inEl = dlg.querySelector('#reschedule-checkin');
        const outEl = dlg.querySelector('#reschedule-checkout');
        const previewEl = dlg.querySelector('#reschedule-preview');
        const errEl = dlg.querySelector('#reschedule-error');
        const submitBtn = dlg.querySelector('#reschedule-submit');
        const formEl = dlg.querySelector('#reschedule-form');

        const allRoomBooked = (HenryData.bookedNights && HenryData.bookedNights[booking.roomCode]) || [];
        const otherBookedNights = new Set(
          allRoomBooked.filter(d => !(d >= curInIso && d < curOutIso))
        );
        const fmtShortVi = (dIso) => (dIso ? dIso.split('-').reverse().join('/') : '');
        const findClashingDates = (ciVal, coVal) => {
          const clashes = [];
          if (!ciVal || !coVal || coVal <= ciVal) return clashes;
          const cur = new Date(ciVal + 'T12:00:00');
          const end = new Date(coVal + 'T12:00:00');
          if (!Number.isFinite(cur.getTime()) || !Number.isFinite(end.getTime())) return clashes;
          let guard = 0;
          while (cur < end && guard++ < 730) {
            const dIso = toIso(cur);
            if (otherBookedNights.has(dIso)) clashes.push(dIso);
            cur.setDate(cur.getDate() + 1);
          }
          return clashes;
        };

        const updatePreview = () => {
          errEl.hidden = true;
          errEl.textContent = '';
          const ciVal = inEl.value;
          if (ciVal) {
            const ciDate = new Date(ciVal + 'T12:00:00');
            if (Number.isFinite(ciDate.getTime())) {
              const nextDay = new Date(ciDate.getFullYear(), ciDate.getMonth(), ciDate.getDate() + 1);
              outEl.min = toIso(nextDay);
            }
          }
          const coVal = outEl.value;
          const n = ciVal && coVal
            ? Math.round((new Date(coVal + 'T12:00:00') - new Date(ciVal + 'T12:00:00')) / 86400000)
            : 0;
          if (!ciVal || !coVal || !Number.isFinite(n) || n <= 0) {
            previewEl.innerHTML = 'Vui lòng chọn ngày trả phòng sau ngày nhận phòng.';
            return;
          }
          const estTotal = n * (Number(booking.pricePerNight) || 0);
          const paidAmt = Number(booking.paidAmount) || 0;
          const clashes = findClashingDates(ciVal, coVal);
          let html = `Dự kiến lịch mới: <b>${n} đêm</b> · Tổng tiền mới: <b>${escHtml(money(estTotal))}</b>`;
          if (clashes.length > 0) {
            html += `<span class="reschedule-avail is-busy">✕ Phòng không còn trống vào ngày ${escHtml(clashes.map(fmtShortVi).join(', '))}. Vui lòng chọn ngày khác.</span>`;
          } else if (ciVal !== curInIso || coVal !== curOutIso) {
            html += `<span class="reschedule-avail is-free">✓ Phòng còn trống trong khoảng ngày bạn chọn.</span>`;
          }
          if (paidAmt > 0 && estTotal < paidAmt) {
            html += `<span class="reschedule-warn">Lưu ý: Tổng tiền mới (${escHtml(money(estTotal))}) thấp hơn số tiền đã thanh toán (${escHtml(money(paidAmt))}) nên không thể giảm thấp hơn số tiền đã thu.</span>`;
          }
          previewEl.innerHTML = html;
        };

        inEl.addEventListener('change', updatePreview);
        inEl.addEventListener('input', updatePreview);
        outEl.addEventListener('change', updatePreview);
        outEl.addEventListener('input', updatePreview);
        updatePreview();

        dlg.querySelector('#reschedule-close-btn')?.addEventListener('click', () => dlg.close());
        dlg.querySelector('#reschedule-cancel')?.addEventListener('click', () => dlg.close());

        formEl.addEventListener('submit', async (e) => {
          e.preventDefault();
          const ciVal = inEl.value;
          const coVal = outEl.value;
          errEl.hidden = true;
          errEl.textContent = '';

          if (!ciVal || !coVal) {
            errEl.textContent = 'Vui lòng chọn đầy đủ ngày nhận và trả phòng mới.';
            errEl.hidden = false;
            return;
          }
          if (ciVal < todayIso) {
            errEl.textContent = 'Ngày nhận phòng mới không được nằm trong quá khứ.';
            errEl.hidden = false;
            return;
          }
          if (coVal <= ciVal) {
            errEl.textContent = 'Ngày trả phòng phải sau ngày nhận phòng.';
            errEl.hidden = false;
            return;
          }
          if (ciVal === curInIso && coVal === curOutIso) {
            errEl.textContent = 'Ngày nhận và trả phòng mới trùng với lịch hiện tại.';
            errEl.hidden = false;
            return;
          }

          const clashes = findClashingDates(ciVal, coVal);
          if (clashes.length > 0) {
            const busyMsg = `Phòng ${booking.roomName} không còn trống vào ngày ${clashes.map(fmtShortVi).join(', ')}. Vui lòng chọn khoảng ngày khác.`;
            errEl.textContent = busyMsg;
            errEl.hidden = false;
            Henry.toast(busyMsg);
            return;
          }

          submitBtn.disabled = true;
          submitBtn.textContent = 'Đang cập nhật lịch...';
          let res;
          try {
            res = await postJson('/api/bookings/reschedule', {
              bookingId: booking.id,
              checkInDate: ciVal,
              checkOutDate: coVal
            });
          } finally {
            submitBtn.disabled = false;
            submitBtn.textContent = 'Xác nhận đổi lịch';
          }

          if (!res || !res.success) {
            if (res && res.requireAuth) {
              dlg.close();
              showAuthRequiredModal();
              return;
            }
            const errMsg = (res && res.message) || 'Không thể đổi lịch đặt phòng.';
            errEl.textContent = errMsg;
            errEl.hidden = false;
            Henry.toast(errMsg);
            return;
          }

          dlg.close();
          Henry.toast(res.message || 'Đổi lịch đặt phòng thành công!');
          setTimeout(() => location.reload(), 700);
        });

        dlg.showModal();
      };

      const renderBookingsPanel = () => {
        const cancelledList = list.filter(b => b.status === 'CANCELLED');
        const filtered = activeStatusFilter === 'CANCELLED'
          ? cancelledList.filter(b => getCancelSubKey(b) === activeCancelSubFilter)
          : list.filter(b => b.status === activeStatusFilter);

        const tabsHtml = filterCategories.map(cat => {
          const count = list.filter(b => b.status === cat.key).length;
          const isActive = activeStatusFilter === cat.key;
          const countHtml = count > 0
            ? `<span class="b-tab-count" aria-label="${count} đơn">${count}</span>`
            : '';
          return `<button type="button" class="booking-status-tab${isActive ? ' is-active' : ''}" data-status-filter="${cat.key}" aria-pressed="${isActive}"><span>${escHtml(cat.label)}</span>${countHtml}</button>`;
        }).join('');

        let cancelSubPanelHtml = '';
        const activeCancelSub = CANCEL_SUB_CATEGORIES.find(s => s.key === activeCancelSubFilter) || CANCEL_SUB_CATEGORIES[0];
        if (activeStatusFilter === 'CANCELLED') {
          const subTabsHtml = CANCEL_SUB_CATEGORIES.map(sub => {
            const subCount = cancelledList.filter(b => getCancelSubKey(b) === sub.key).length;
            const isSubActive = activeCancelSubFilter === sub.key;
            const subCountHtml = subCount > 0
              ? `<span class="b-subtab-count" aria-label="${subCount} đơn">${subCount}</span>`
              : '';
            return `<button type="button" class="cancel-subtab ${sub.btnCls}${isSubActive ? ' is-active' : ''}" data-cancel-subfilter="${sub.key}" aria-pressed="${isSubActive}"><span>${escHtml(sub.label)}</span>${subCountHtml}</button>`;
          }).join('');

          cancelSubPanelHtml = `<div class="cancel-subtabs" role="group" aria-label="Phân loại đơn đã hủy">${subTabsHtml}</div>`;
        }

        let bodyHtml;
        if (filtered.length > 0) {
          bodyHtml = `<div class="booking-list">` + filtered.map(b => {
            const meta = getStatusMeta(b.status, b.statusDisplay);
            const detailUrl = `booking-detail.html?code=${encodeURIComponent(b.bookingCode)}`;
            const payActionHtml = b.status === 'PENDING_PAYMENT'
              ? `<a class="btn btn-primary btn-compact" href="${detailUrl}">Tiếp tục thanh toán</a>`
              : '';
            const rescheduleActionHtml = ['PENDING_PAYMENT', 'WAITING_CONFIRMATION', 'CONFIRMED'].includes(b.status)
              ? `<button type="button" class="btn-reschedule" data-reschedule-id="${b.id}">Đổi lịch</button>`
              : '';
            const cancelInfo = b.status === 'CANCELLED' ? getCancelRefundInfo(b) : null;
            const badgesHtml = cancelInfo
              ? `<div class="booking-card-badges"><span class="status ${escHtml(meta.cls)}">${escHtml(meta.label)}</span><span class="refund-pill ${escHtml(cancelInfo.badgeCls)}">${escHtml(cancelInfo.badgeLabel)}</span></div>`
              : `<span class="status ${escHtml(meta.cls)}">${escHtml(meta.label)}</span>`;
            const reasonHtml = cancelInfo
              ? `<p class="booking-cancel-reason ${escHtml(cancelInfo.boxCls)}">${escHtml(cancelInfo.detailNote)}</p>`
              : '';
            return `
              <article class="booking-card-item">
                <img class="booking-card-thumb" src="assets/images/${escHtml(b.roomImage || 'photo-03.jpg')}" alt="Phòng ${escHtml(b.roomName)}">
                <div class="booking-card-body">
                  <div class="booking-card-top">
                    ${badgesHtml}
                    <span class="booking-code-tag">Mã đơn: <b>${escHtml(b.bookingCode)}</b></span>
                  </div>
                  <h3>${escHtml(b.roomName)}</h3>
                  <p class="booking-card-meta">${escHtml(fmtDateVi(b.checkInDate))} – ${escHtml(fmtDateVi(b.checkOutDate))} · ${Number(b.nights) || 0} đêm · ${(Number(b.adults) || 0) + (Number(b.children) || 0)} khách</p>
                  <p class="booking-card-price">Tổng tiền: <b>${escHtml(money(b.totalAmount))}</b> <span class="muted">(Đã thanh toán: ${escHtml(money(b.paidAmount))})</span></p>
                  ${reasonHtml}
                  <div class="booking-card-actions">
                    ${payActionHtml}
                    <a class="btn-link" href="${detailUrl}">Xem chi tiết đơn<span data-icon="arrow">${Henry.icon('arrow')}</span></a>
                    ${rescheduleActionHtml}
                  </div>
                </div>
              </article>`;
          }).join('') + `</div>`;
        } else if (list.length === 0) {
          bodyHtml = `<div class="booking-empty-tab"><h3>Bạn chưa có đơn đặt phòng nào</h3><p>Hãy chọn căn phòng yêu thích cho kỳ nghỉ tiếp theo của bạn.</p><a class="btn btn-primary" href="rooms.html">Tìm và đặt phòng</a></div>`;
        } else if (activeStatusFilter === 'CANCELLED') {
          bodyHtml = `<div class="booking-empty-tab"><p>Không có đơn nào ở mục <b>Đã hủy phòng – ${escHtml(activeCancelSub.label)}</b>.</p></div>`;
        } else {
          const activeLabel = filterCategories.find(c => c.key === activeStatusFilter)?.label || '';
          bodyHtml = `<div class="booking-empty-tab"><p>Không có đơn nào ở mục <b>${escHtml(activeLabel)}</b>.</p></div>`;
        }

        const headerCountText = `${filtered.length} đơn`;

        bookingsPanel.innerHTML = `
          <div class="panel">
            <div class="panel-heading">
              <h2>Đơn đặt phòng của tôi</h2>
              <span class="small muted">${escHtml(headerCountText)}</span>
            </div>
            <div class="booking-status-tabs" role="group" aria-label="Lọc đơn theo trạng thái">
              ${tabsHtml}
            </div>
            ${cancelSubPanelHtml}
            ${bodyHtml}
          </div>`;

        bookingsPanel.querySelectorAll('[data-status-filter]').forEach(btn => {
          btn.addEventListener('click', () => {
            const nextStatus = btn.dataset.statusFilter || filterCategories[0].key;
            if (nextStatus === 'CANCELLED' && activeStatusFilter !== 'CANCELLED') {
              const hasInCurrentSub = cancelledList.some(b => getCancelSubKey(b) === activeCancelSubFilter);
              if (!hasInCurrentSub) {
                activeCancelSubFilter = pickDefaultCancelSubFilter();
              }
            }
            activeStatusFilter = nextStatus;
            renderBookingsPanel();
          });
        });

        bookingsPanel.querySelectorAll('[data-cancel-subfilter]').forEach(btn => {
          btn.addEventListener('click', () => {
            activeCancelSubFilter = btn.dataset.cancelSubfilter || 'WAITING_REFUND';
            renderBookingsPanel();
          });
        });

        bookingsPanel.querySelectorAll('[data-reschedule-id]').forEach(btn => {
          btn.addEventListener('click', () => {
            const target = list.find(item => Number(item.id) === Number(btn.dataset.rescheduleId));
            if (target) openRescheduleModal(target);
          });
        });
      };

      renderBookingsPanel();
    }
  }

  document.addEventListener('DOMContentLoaded', () => {
    syncHeaderUser();
    initHomePage();
    initAuthPages();
    initRoomDetailPage();
    initBookingDetailPage();
    initProfilePage();
  });

  return { isUserAuthenticated, showAuthRequiredModal, closeAuthRequiredModal };
})();
