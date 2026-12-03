document.addEventListener('DOMContentLoaded',()=>{
  const escHtml=(str)=>String(str??'').replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/"/g,'&quot;').replace(/'/g,'&#39;');
  const form=document.getElementById('search-form');const filters=document.getElementById('room-filters');const grid=document.getElementById('rooms-grid');const minPrice=document.getElementById('min-price');const maxPrice=document.getElementById('max-price');const digits=el=>Number(el.value.replace(/\D/g,''))||0;

  function isRoomAvailable(roomId, checkin, checkout){
    if(!checkin || !checkout || checkout <= checkin) return true;
    const booked = (HenryData.bookedNights && HenryData.bookedNights[roomId]) || [];
    return !booked.some(stayDate => stayDate >= checkin && stayDate < checkout);
  }

  function getGuestCounts(){
    const q=new URLSearchParams(location.search);
    const readCount=(key,fallback=0)=>{
      const el=document.querySelector(`[data-count="${key}"]`);
      if(el) return parseInt(el.textContent,10)||0;
      return parseInt(q.get(key)||'',10)||fallback;
    };
    const adults=Math.max(1,readCount('adults',Number(form.elements.guests.value)||2));
    const children=Math.max(0,readCount('children',0));
    const infants=Math.max(0,readCount('infants',0));
    const pets=Math.max(0,readCount('pets',0));
    const guests=Number(form.elements.guests.value)||(adults+children)||1;
    return {adults,children,infants,pets,guests};
  }

  function render(){
    const types=[...filters.querySelectorAll('[name=type]:checked')].map(e=>e.value);
    const amenities=[...filters.querySelectorAll('[name=amenity]:checked')].map(e=>e.value);
    const {adults,children,infants,pets,guests}=getGuestCounts();
    const checkin=form.elements.checkin.value,checkout=form.elements.checkout.value;
    let rooms=HenryData.rooms.filter(r=>
      isRoomAvailable(r.id, checkin, checkout) &&
      r.price>=digits(minPrice) &&
      (!digits(maxPrice)||r.price<=digits(maxPrice)) &&
      r.guests>=guests &&
      (!pets || r.pets) &&
      (!types.length||types.includes(r.type)) &&
      amenities.every(a=>r.amenities.includes(a))
    );
    document.getElementById('result-count').textContent=`${rooms.length} phòng phù hợp`;
    const date=d=>new Date(d+'T12:00:00').toLocaleDateString('vi-VN',{day:'2-digit',month:'2-digit'});
    const extraParts=[];
    if(infants>0) extraParts.push(`${infants} em bé`);
    if(pets>0) extraParts.push(`${pets} thú cưng`);
    const extraTxt=extraParts.length?' · '+extraParts.join(' · '):'';
    document.getElementById('search-summary').textContent=`${checkin&&checkout?date(checkin)+' – '+date(checkout)+' · ':''}${guests} khách${extraTxt} · 1 phòng · HENRY homestay`;
    const querySuffix = (roomId) => {
      const p = new URLSearchParams();
      p.set('room', roomId);
      if(checkin) p.set('checkin', checkin);
      if(checkout) p.set('checkout', checkout);
      if(guests) p.set('guests', String(guests));
      p.set('adults', String(adults));
      if(children) p.set('children', String(children));
      if(infants) p.set('infants', String(infants));
      if(pets) p.set('pets', String(pets));
      return 'room-detail.html?' + p.toString();
    };
    grid.innerHTML=rooms.length?rooms.map(r=>`<article class="room-card"><div class="room-image"><a href="${querySuffix(r.id)}" aria-label="Xem phòng ${escHtml(r.name)}"><img src="assets/images/${escHtml(r.image||'photo-02.jpg')}" alt="Không gian phòng ${escHtml(r.name)}" width="500" height="420"></a></div><a href="${querySuffix(r.id)}"><h3>${escHtml(r.name)}</h3></a><p class="meta">${escHtml(r.view)}</p><p class="meta">${Number(r.guests)||1} khách · ${escHtml(r.bed)} · ${Number(r.area)||0} m²</p><div class="room-tags"><span>Wi-Fi</span><span>${r.amenities.includes('balcony')?'Ban công riêng':'Điều hòa'}</span>${r.pets?'<span>Cho phép thú cưng</span>':''}</div><p class="price"><strong>${escHtml(HenryData.money(r.price))}</strong><span class="muted"> / đêm</span></p></article>`).join(''):`<div class="empty"><h3>Chưa có phòng phù hợp</h3><p>Thử đổi ngày nhận/trả phòng, tăng ngân sách hoặc bỏ bớt tiện nghi để xem thêm phòng.</p><button class="btn" id="empty-reset">Xóa bộ lọc</button></div>`;
    document.getElementById('empty-reset')?.addEventListener('click',reset);
  }
  function reset(){filters.reset();render();}
  form.addEventListener('submit',e=>{
    e.preventDefault();
    if(!form.elements.checkin.value||!form.elements.checkout.value){Henry.toast('Vui lòng chọn ngày nhận và trả phòng.');return;}
    const {adults,children,infants,pets,guests}=getGuestCounts();
    const q=new URLSearchParams(new FormData(form));
    q.set('guests',String(guests));
    q.set('adults',String(adults));
    q.set('children',String(children));
    q.set('infants',String(infants));
    q.set('pets',String(pets));
    history.replaceState(null,'','?'+q.toString());
    render();
    Henry.toast('Đã cập nhật kết quả phòng trống từ CSDL.');
  });
  document.addEventListener('henry-search',render);
  [minPrice,maxPrice].forEach(el=>el.addEventListener('input',()=>{const n=digits(el);el.value=n?new Intl.NumberFormat('vi-VN').format(n):'';}));
  document.getElementById('back-link').addEventListener('click',()=>{if(history.length>1&&document.referrer)history.back();else location.href='index.html';});
  filters.addEventListener('input',render);document.getElementById('reset-filters').addEventListener('click',reset);
  document.getElementById('filter-toggle').addEventListener('click',e=>{const open=filters.classList.toggle('is-open');e.currentTarget.setAttribute('aria-expanded',String(open));});render();
});
