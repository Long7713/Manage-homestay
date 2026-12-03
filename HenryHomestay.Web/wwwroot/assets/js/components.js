/* Shared navigation, footer and icons. Classic script works with file:// too. */
const Henry = (() => {
  const paths = {search:'<circle cx="10.5" cy="10.5" r="6.5"/><path d="m16 16 4 4"/>',menu:'<path d="M4 6h16M4 12h16M4 18h16"/>',user:'<circle cx="12" cy="8" r="4"/><path d="M4 21v-2a8 8 0 0 1 16 0v2"/>',arrow:'<path d="m9 5 7 7-7 7"/>',back:'<path d="m14 5-7 7 7 7M7 12h14"/>',heart:'<path d="M20.8 4.6a5.5 5.5 0 0 0-7.8 0L12 5.7l-1.1-1.1a5.5 5.5 0 0 0-7.8 7.8L12 21l8.8-8.6a5.5 5.5 0 0 0 0-7.8Z"/>',eye:'<path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12Z"/><circle cx="12" cy="12" r="3"/>',check:'<path d="m5 12 4 4L20 5"/>',close:'<path d="m6 6 12 12M6 18 18 6"/>',filter:'<path d="M4 7h16M4 17h16"/><circle cx="8" cy="7" r="2" fill="white"/><circle cx="16" cy="17" r="2" fill="white"/>',calendar:'<rect x="3" y="5" width="18" height="16" rx="3"/><path d="M7 3v4M17 3v4M3 11h18"/>',shield:'<path d="m12 3 8 3v6c0 5-8 9-8 9s-8-4-8-9V6l8-3Z"/><path d="m8 12 3 3 5-5"/>',print:'<path d="M6 9V3h12v6M6 17H3V9h18v8h-3"/><path d="M6 14h12v7H6zM17 11h1"/>',copy:'<rect x="8" y="8" width="12" height="13" rx="2"/><path d="M15 8V3H3v13h5"/>',mail:'<rect x="3" y="5" width="18" height="14" rx="2"/><path d="m3 7 9 6 9-6"/>',book:'<path d="M4 3h16v18H4zM8 7h8M8 11h6"/>',logout:'<path d="M9 3H4v18h5M10 12h11m-4-4 4 4-4 4"/>'};
  function escHtml(str){return String(str??'').replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/"/g,'&quot;').replace(/'/g,'&#39;');}
  function icon(name){return `<svg class="icon" viewBox="0 0 24 24" aria-hidden="true">${paths[name]||paths.arrow}</svg>`;}
  const brand=`<a class="brand-text" data-purpose="brand-logo" href="index.html" aria-label="HENRY homestay — Trang chủ">HENRY HOMESTAY</a>`;
  function checkAuthState(){
    if (document.body && document.body.dataset.auth === 'guest') {
      if (typeof HenryData !== 'undefined') HenryData.currentUser = null;
      return false;
    }
    if (location.protocol.startsWith('http')) {
      return typeof HenryData !== 'undefined' && !!HenryData.currentUser;
    }
    const hasAuthCookie = document.cookie.split(';').some(c => c.trim().startsWith('HenryUserId='));
    let hasLocalFlag = false;
    try { hasLocalFlag = localStorage.getItem('henry-logged-in') === '1'; } catch {}
    if (!hasAuthCookie && !hasLocalFlag) {
      if (typeof HenryData !== 'undefined') HenryData.currentUser = null;
      return false;
    }
    return true;
  }
  function init(){
    const isAuthed = checkAuthState();
    const page=document.body.dataset.page;
    const slot=document.querySelector('[data-site-header]');
    const currentUser=(isAuthed&&typeof HenryData!=='undefined'&&HenryData.currentUser)?HenryData.currentUser:null;
    const accountHtml=currentUser
      ?`<div class="account-wrap" data-purpose="user-menu"><button class="account-button" data-purpose="user-account-pill" aria-label="Menu tài khoản" aria-expanded="false" aria-controls="account-dropdown">${icon('menu')}<span class="account-name" data-purpose="user-name">${escHtml(currentUser.fullName)}</span></button><nav class="account-menu" id="account-dropdown" aria-label="Tài khoản" hidden><a href="profile.html">Thông tin cá nhân</a><a href="profile.html#bookings">Đơn đặt phòng của tôi</a><a href="login.html" data-action="logout">Đăng xuất</a></nav></div>`
      :`<div class="account-wrap auth-buttons-wrap" data-purpose="guest-auth-buttons"><a class="header-auth-btn header-login-btn" data-purpose="login-button" href="login.html">Đăng nhập</a><a class="header-auth-btn header-register-btn" data-purpose="register-button" href="register.html">Đăng ký</a></div>`;
    if(slot){
      slot.innerHTML=`<header class="site-header home-style" data-purpose="site-navigation-bar"><div class="container header-inner">${brand}<nav class="main-nav" id="main-navigation" data-purpose="nav-links" aria-label="Điều hướng chính"><a href="index.html" ${page==='home'?'aria-current="page"':''}>Trang chủ</a><a href="food.html" ${page==='food'?'aria-current="page"':''}>Ẩm thực</a><a href="contact.html" ${page==='contact'?'aria-current="page"':''}>Liên hệ</a></nav><div class="row"><button class="btn btn-icon mobile-toggle" aria-label="Mở menu điều hướng" aria-expanded="false" aria-controls="main-navigation">${icon('menu')}</button>${accountHtml}</div></div></header>`;
    }
    const footer=document.querySelector('[data-site-footer]');
    if(footer&&(page==='rooms'||page==='food'||page==='booking'))footer.innerHTML=`<footer class="hf" id="contact"><div class="hf-main"><div class="hf-col1"><span class="hf-name">HENRY</span><span class="hf-sub">HOMESTAY</span><p class="hf-quote">Những ngôi nhà cổ được hồi sinh trong lòng 36 phố phường.</p><div class="hf-orn"><span>✦</span><i></i><span>✦</span></div><p class="hf-h">GIỜ HỖ TRỢ</p><p class="hf-t">Thứ 2 - Chủ nhật · 9:00 - 23:00</p></div><div class="hf-col2"><h4>THÔNG TIN LIÊN HỆ</h4><ul><li><span class="hf-ic"><svg viewBox="0 0 24 24" fill="currentColor"><path d="M24 12.073c0-6.627-5.373-12-12-12s-12 5.373-12 12c0 5.99 4.388 10.954 10.125 11.854v-8.385H7.078v-3.47h3.047V9.43c0-3.007 1.792-4.669 4.533-4.669 1.312 0 2.686.235 2.686.235v2.953H15.83c-1.491 0-1.956.925-1.956 1.874v2.25h3.328l-.532 3.47h-2.796v8.385C19.612 23.027 24 18.062 24 12.073z"/></svg></span><a href="#">Homestay HENRY</a></li><li><span class="hf-ic"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 5a2 2 0 012-2h3.28a1 1 0 01.948.684l1.498 4.493a1 1 0 01-.502 1.21l-2.257 1.13a11.042 11.042 0 005.516 5.516l1.13-2.257a1 1 0 011.21-.502l4.493 1.498a1 1 0 01.684.949V19a2 2 0 01-2 2h-1C9.716 21 3 14.284 3 6V5z"/></svg></span><a href="mailto:hello@henry.example">Chưa cập nhật</a></li><li><span class="hf-ic"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 8l7.89 5.26a2 2 0 002.22 0L21 8M5 19h14a2 2 0 002-2V7a2 2 0 00-2-2H5a2 2 0 00-2 2v10a2 2 0 002 2z"/></svg></span><a href="mailto:hello@henry.example">hello@henry.example</a></li></ul></div></div><div class="hf-bottom"><div>© 2026 HOMESTAY HENRY</div><div class="hf-loc"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M17.657 16.657L13.414 20.9a1.998 1.998 0 01-2.827 0l-4.244-4.243a8 8 0 1111.314 0z"/><path d="M15 11a3 3 0 11-6 0 3 3 0 016 0z"/></svg><span>THANH PHO HO CHI MINH, VIET NAM</span></div></div></footer>`;else if(footer)footer.innerHTML=`<footer class="site-footer" id="contact"><div class="container footer-inner"><div>${brand}<p class="small muted" style="margin-top:12px">Một chốn dừng chân, nhiều điều để nhớ.</p></div><div class="footer-links"><a href="rooms.html">Khám phá phòng</a><a href="food.html">Bếp nhà HENRY</a><a href="mailto:hello@henry.example">hello@henry.example</a></div><p class="small muted">© 2026 HENRY homestay<br>Giao diện mẫu · Dữ liệu minh họa</p></div></footer>`;
    document.querySelectorAll('[data-icon]').forEach(el=>el.innerHTML=icon(el.dataset.icon));
    document.querySelector('.account-button')?.addEventListener('click',e=>{const b=e.currentTarget;const open=b.getAttribute('aria-expanded')==='true';b.setAttribute('aria-expanded',String(!open));{const m=document.querySelector('.account-menu');open?HenryPopup.hide(m):HenryPopup.show(m);}});
    document.querySelector('.mobile-toggle')?.addEventListener('click',e=>{const open=document.querySelector('.main-nav').classList.toggle('is-open');e.currentTarget.setAttribute('aria-expanded',String(open));});
    document.addEventListener('click', async e => {
      if(!e.target.closest('.account-wrap'))closeAccount();
      const logoutLink = e.target.closest('[data-action="logout"], nav.account-nav a[href="login.html"]');
      if (logoutLink) {
        e.preventDefault();
        try {
          localStorage.removeItem('henry-logged-in');
          localStorage.removeItem('henry-user');
        } catch {}
        document.cookie = 'HenryUserId=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT';
        try { await fetch('/api/auth/logout', { method: 'POST' }); } catch {}
        location.href = 'login.html';
      }
    });
    document.addEventListener('keydown',e=>{if(e.key==='Escape'){closeAccount();document.querySelector('.main-nav')?.classList.remove('is-open');document.querySelector('.mobile-toggle')?.setAttribute('aria-expanded','false');}});
    document.querySelectorAll('[data-open-dialog]').forEach(b=>b.addEventListener('click',()=>document.getElementById(b.dataset.openDialog).showModal()));
    document.querySelectorAll('[data-close-dialog]').forEach(b=>b.addEventListener('click',()=>b.closest('dialog').close()));
    document.querySelectorAll('dialog').forEach(d=>d.addEventListener('click',e=>{if(e.target===d){const r=d.getBoundingClientRect();if(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom)d.close();}}));
  }
  function closeAccount(){const m=document.querySelector('.account-menu');if(m)HenryPopup.hide(m);document.querySelector('.account-button')?.setAttribute('aria-expanded','false');}
  let toastTimer;function toast(message){let el=document.querySelector('.toast');if(!el){el=document.createElement('div');el.className='toast';el.setAttribute('role','status');document.body.append(el);}el.textContent=message;el.hidden=false;clearTimeout(toastTimer);toastTimer=setTimeout(()=>el.hidden=true,4500);}
  document.addEventListener('DOMContentLoaded',init);
  return {icon,toast,escHtml,checkAuthState};
})();
