using HenryHomestay.Core.Entities;
using HenryHomestay.Core.Models;
using HenryHomestay.DAL;
using Microsoft.EntityFrameworkCore;

namespace HenryHomestay.BLL;

internal static class ServiceHelpers
{
    internal static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return string.Empty;

        return new string(phone.Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '.').ToArray());
    }

    internal static string NormalizeEmail(string? email)
    {
        return string.IsNullOrWhiteSpace(email) ? string.Empty : email.Trim().ToLowerInvariant();
    }

    internal static string NormalizeCccd(string? cccd)
    {
        if (string.IsNullOrWhiteSpace(cccd))
            return string.Empty;

        return new string(cccd.Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '.').ToArray());
    }

    internal static bool IsValidCccd(string? cccd)
    {
        var clean = NormalizeCccd(cccd);
        return clean.Length == 12 && clean.All(char.IsDigit);
    }

    internal static void SyncRoomPendingPaymentStatus(HenryDbContext db, int roomId)
    {
        var room = db.Rooms.FirstOrDefault(r => r.Id == roomId);
        if (room == null || room.Status == "HIDDEN")
            return;

        var now = DateTime.Now;
        bool hasActivePaymentHold = db.BookingRooms
            .Include(br => br.Booking)
            .Any(br =>
                br.RoomId == roomId &&
                br.Booking != null &&
                br.Booking.Status == "PENDING_PAYMENT" &&
                br.Booking.ExpiresAt != null &&
                br.Booking.ExpiresAt >= now);

        if (hasActivePaymentHold)
        {
            if (room.Status != "PENDING_PAYMENT")
            {
                room.Status = "PENDING_PAYMENT";
                room.UpdatedAt = now;
            }
        }
        else if (room.Status == "PENDING_PAYMENT")
        {
            room.Status = "ACTIVE";
            room.UpdatedAt = now;
        }
    }

    internal static string GenerateUniquePaymentCode(HenryDbContext db)
    {
        int nextSeq = db.Payments.Count() + db.Payments.Local.Count(p => p.Id == 0) + 1;
        string code = $"GD-{nextSeq}";
        while (db.Payments.Any(p => p.PaymentCode == code) || db.Payments.Local.Any(p => p.PaymentCode == code))
        {
            nextSeq++;
            code = $"GD-{nextSeq}";
        }
        return code;
    }

    internal static int ExpireOverdueBookings(HenryDbContext db)
    {
        var now = DateTime.Now;
        var overdue = db.Bookings
            .Include(b => b.BookingRooms)
            .Include(b => b.RoomNights)
            .Include(b => b.Payments)
            .Where(b => b.Status == "PENDING_PAYMENT" && b.ExpiresAt != null && b.ExpiresAt < now)
            .ToList();

        if (overdue.Count == 0)
            return 0;

        var affectedRoomIds = new HashSet<int>();
        foreach (var bk in overdue)
        {
            foreach (var br in bk.BookingRooms)
                affectedRoomIds.Add(br.RoomId);

            bk.Status = "CANCELLED";
            bk.CancelledAt = now;
            bk.CancelReason = "Quá thời gian giữ chỗ thanh toán (15 phút)";
            bk.RefundStatus = bk.PaidAmount > 0 ? "WAITING_REFUND" : "NONE";
            bk.UpdatedAt = now;

            if (bk.RoomNights.Count > 0)
                db.RoomNights.RemoveRange(bk.RoomNights);

            foreach (var p in bk.Payments.Where(p => p.Status == "PENDING"))
            {
                p.Status = "CANCELLED";
            }
        }

        db.SaveChanges();

        foreach (int roomId in affectedRoomIds)
            SyncRoomPendingPaymentStatus(db, roomId);
        if (affectedRoomIds.Count > 0)
            db.SaveChanges();

        return overdue.Count;
    }
}

public class AuthService
{
    public OperationResult<User> Login(string account, string password, bool requireAdminOrStaff = false)
    {
        if (string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(password))
            return OperationResult<User>.Fail("Vui lòng nhập đầy đủ tài khoản và mật khẩu.");

        var normalizedEmail = ServiceHelpers.NormalizeEmail(account);
        var cleanPhone = ServiceHelpers.NormalizePhone(account);

        using var db = DatabaseConfigManager.CreateDbContext();
        var user = db.Users.FirstOrDefault(u =>
            u.Email.ToLower() == normalizedEmail ||
            (!string.IsNullOrEmpty(cleanPhone) && u.Phone.Replace(" ", "").Replace("-", "").Replace(".", "") == cleanPhone));

        if (user == null || user.PasswordHash != password)
            return OperationResult<User>.Fail("Email/Số điện thoại hoặc mật khẩu không chính xác.");

        if (user.IsLocked)
            return OperationResult<User>.Fail("Tài khoản này đã bị khóa. Vui lòng liên hệ quản trị viên.");

        if (requireAdminOrStaff && user.Role != "ADMIN" && user.Role != "STAFF")
            return OperationResult<User>.Fail("Tài khoản khách hàng không có quyền truy cập hệ thống quản trị Desktop.");

        return OperationResult<User>.Ok(user, $"Xin chào {user.FullName}!");
    }

    public OperationResult<User> RegisterCustomer(string fullName, string email, string phone, string password, string? cccd = null)
    {
        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(password))
            return OperationResult<User>.Fail("Vui lòng điền đầy đủ họ tên, email, số điện thoại và mật khẩu.");

        if (password.Length < 6)
            return OperationResult<User>.Fail("Mật khẩu phải có ít nhất 6 ký tự.");

        var normEmail = ServiceHelpers.NormalizeEmail(email);
        var normPhone = ServiceHelpers.NormalizePhone(phone);
        if (string.IsNullOrEmpty(normPhone))
            return OperationResult<User>.Fail("Số điện thoại không hợp lệ.");

        using var db = DatabaseConfigManager.CreateDbContext();
        if (db.Users.Any(u => u.Email.ToLower() == normEmail))
            return OperationResult<User>.Fail("Email này đã được sử dụng cho một tài khoản khác.");

        if (db.Users.Any(u => u.Phone.Replace(" ", "").Replace("-", "").Replace(".", "") == normPhone))
            return OperationResult<User>.Fail("Số điện thoại này đã được đăng ký.");

        var user = new User
        {
            FullName = fullName.Trim(),
            Email = normEmail,
            Phone = normPhone,
            Cccd = string.IsNullOrWhiteSpace(cccd) ? null : cccd.Trim(),
            PasswordHash = password,
            Role = "CUSTOMER",
            IsLocked = false,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        };
        db.Users.Add(user);
        db.SaveChanges();

        return OperationResult<User>.Ok(user, "Đăng ký tài khoản thành công!");
    }

    public User? GetUserById(long userId)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        return db.Users.FirstOrDefault(u => u.Id == userId && !u.IsLocked);
    }

    public OperationResult<User> UpdateProfile(long userId, string fullName, string email, string phone, string? cccd, DateTime? dob)
    {
        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email))
            return OperationResult<User>.Fail("Họ tên và email không được để trống.");

        using var db = DatabaseConfigManager.CreateDbContext();
        var user = db.Users.FirstOrDefault(u => u.Id == userId);
        if (user == null)
            return OperationResult<User>.Fail("Không tìm thấy tài khoản.");

        if (user.IsLocked)
            return OperationResult<User>.Fail("Tài khoản này đã bị khóa. Không thể cập nhật hồ sơ.");

        var normEmail = ServiceHelpers.NormalizeEmail(email);
        var normPhone = string.IsNullOrWhiteSpace(phone)
            ? ServiceHelpers.NormalizePhone(user.Phone)
            : ServiceHelpers.NormalizePhone(phone);
        if (string.IsNullOrEmpty(normPhone))
            return OperationResult<User>.Fail("Số điện thoại không hợp lệ.");

        if (db.Users.Any(u => u.Id != userId && u.Email.ToLower() == normEmail))
            return OperationResult<User>.Fail("Email này đã thuộc về tài khoản khác.");

        if (db.Users.Any(u => u.Id != userId && u.Phone.Replace(" ", "").Replace("-", "").Replace(".", "") == normPhone))
            return OperationResult<User>.Fail("Số điện thoại này đã thuộc về tài khoản khác.");

        user.FullName = fullName.Trim();
        user.Email = normEmail;
        user.Phone = normPhone;
        user.Cccd = string.IsNullOrWhiteSpace(cccd) ? null : cccd.Trim();
        user.DateOfBirth = dob;
        user.UpdatedAt = DateTime.Now;
        db.SaveChanges();

        return OperationResult<User>.Ok(user, "Đã cập nhật hồ sơ cá nhân thành công.");
    }

    public OperationResult ChangePassword(long userId, string currentPassword, string newPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            return OperationResult.Fail("Mật khẩu mới phải từ 6 ký tự trở lên.");

        using var db = DatabaseConfigManager.CreateDbContext();
        var user = db.Users.FirstOrDefault(u => u.Id == userId);
        if (user == null)
            return OperationResult.Fail("Không tìm thấy người dùng.");

        if (user.IsLocked)
            return OperationResult.Fail("Tài khoản này đã bị khóa. Không thể đổi mật khẩu.");

        if (user.PasswordHash != currentPassword)
            return OperationResult.Fail("Mật khẩu hiện tại không đúng.");

        user.PasswordHash = newPassword;
        user.UpdatedAt = DateTime.Now;
        db.SaveChanges();
        return OperationResult.Ok("Đổi mật khẩu thành công.");
    }
}

public class RoomService
{
    public List<RoomDisplayDto> GetRooms(bool includeHidden = false, long? currentUserId = null)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        ServiceHelpers.ExpireOverdueBookings(db);

        var activeBookings = db.BookingRooms
            .Include(br => br.Booking)
            .Where(br => br.Booking != null && br.Booking.Status != "CANCELLED" && br.Booking.Status != "COMPLETED")
            .ToList();

        var query = db.Rooms
            .Include(r => r.RoomType)
            .Include(r => r.RoomImages)
            .Include(r => r.RoomAmenities)
                .ThenInclude(ra => ra.Amenity)
            .AsQueryable();

        if (!includeHidden)
            query = query.Where(r => r.Status != "HIDDEN");

        var rooms = query.OrderBy(r => r.RoomCode).ToList();

        return rooms.Select(r =>
        {
            var rBookings = activeBookings.Where(b => b.RoomId == r.Id).Select(b => b.Booking!).ToList();
            string occ = "Chưa ai đặt";
            if (rBookings.Any(b => b.Status == "CHECKED_IN"))
                occ = "Đang hoạt động (có người ở)";
            else if (r.Status == "PENDING_PAYMENT" || rBookings.Any(b => b.Status == "PENDING_PAYMENT"))
                occ = "Đang chờ thanh toán";
            else if (rBookings.Any(b => b.Status == "WAITING_CONFIRMATION"))
                occ = "Chờ xác nhận";
            else if (rBookings.Any())
                occ = "Đã có lịch đặt";

            var primaryImg = r.RoomImages.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.DisplayOrder).FirstOrDefault()?.ImageUrl ?? "photo-02.jpg";

            return new RoomDisplayDto
            {
                Id = r.Id,
                RoomCode = r.RoomCode,
                Name = r.Name,
                RoomTypeId = r.RoomTypeId,
                TypeCode = r.RoomType?.Code ?? "double",
                TypeName = r.RoomType?.Name ?? "Phòng đôi",
                AreaM2 = r.AreaM2,
                BedInfo = r.BedInfo ?? "1 giường Queen",
                ViewDescription = r.ViewDescription ?? "Tầm nhìn thoáng đãng",
                Description = r.Description ?? "",
                MaxGuests = r.MaxGuests,
                AllowPets = r.AllowPets,
                PricePerNight = r.PricePerNight,
                Status = r.Status,
                PrimaryImage = primaryImg,
                AmenityCodes = r.RoomAmenities.Where(a => a.Amenity != null).Select(a => a.Amenity!.Code).ToList(),
                AmenityNames = r.RoomAmenities.Where(a => a.Amenity != null).Select(a => a.Amenity!.Name).ToList(),
                OccupancyStatus = occ
            };
        }).ToList();
    }

    public List<RoomDisplayDto> SearchRooms(
        DateTime? checkIn,
        DateTime? checkOut,
        int guests = 1,
        bool hasPets = false,
        decimal? minPrice = null,
        decimal? maxPrice = null,
        List<string>? typeCodes = null,
        List<string>? amenityCodes = null,
        long? currentUserId = null)
    {
        if (checkIn.HasValue && checkOut.HasValue && checkOut.Value.Date <= checkIn.Value.Date)
            return new List<RoomDisplayDto>();

        var allRooms = GetRooms(includeHidden: false, currentUserId: currentUserId);

        HashSet<int> busyRoomIds = new();
        if (checkIn.HasValue && checkOut.HasValue && checkOut.Value.Date > checkIn.Value.Date)
        {
            var ci = checkIn.Value.Date;
            var co = checkOut.Value.Date;
            using var db = DatabaseConfigManager.CreateDbContext();
            busyRoomIds = db.RoomNights
                .Include(rn => rn.Booking)
                .Where(rn => rn.StayDate >= ci && rn.StayDate < co && rn.Booking != null && rn.Booking.Status != "CANCELLED")
                .Select(rn => rn.RoomId)
                .ToHashSet();
        }

        return allRooms.Where(r =>
            !busyRoomIds.Contains(r.Id) &&
            r.MaxGuests >= Math.Max(1, guests) &&
            (!hasPets || r.AllowPets) &&
            (!minPrice.HasValue || minPrice.Value <= 0 || r.PricePerNight >= minPrice.Value) &&
            (!maxPrice.HasValue || maxPrice.Value <= 0 || r.PricePerNight <= maxPrice.Value) &&
            (typeCodes == null || typeCodes.Count == 0 || typeCodes.Contains(r.TypeCode)) &&
            (amenityCodes == null || amenityCodes.Count == 0 || amenityCodes.All(a => r.AmenityCodes.Contains(a)))
        ).ToList();
    }

    public RoomDisplayDto? GetRoomByCodeOrId(string? codeOrId, long? currentUserId = null, bool includeHidden = false)
    {
        var rooms = GetRooms(includeHidden: includeHidden, currentUserId: currentUserId);
        if (string.IsNullOrWhiteSpace(codeOrId))
            return rooms.FirstOrDefault();

        var key = codeOrId.Trim();
        return rooms.FirstOrDefault(r =>
            r.RoomCode.Equals(key, StringComparison.OrdinalIgnoreCase) ||
            r.Id.ToString() == key);
    }

    public List<RoomType> GetRoomTypes()
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        return db.RoomTypes.OrderBy(t => t.Id).ToList();
    }

    public List<Amenity> GetAllAmenities()
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        return db.Amenities.OrderBy(a => a.Id).ToList();
    }

    public OperationResult SaveRoom(
        int? id,
        string roomCode,
        string name,
        int roomTypeId,
        int areaM2,
        string bedInfo,
        string viewDesc,
        string description,
        byte maxGuests,
        bool allowPets,
        decimal pricePerNight,
        string status,
        string imageUrl,
        List<string>? amenityCodes)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(roomCode))
            return OperationResult.Fail("Tên phòng và mã phòng không được để trống.");
        if (pricePerNight <= 0)
            return OperationResult.Fail("Giá phòng mỗi đêm phải lớn hơn 0.");
        if (maxGuests < 1)
            return OperationResult.Fail("Số khách tối đa phải từ 1 trở lên.");

        using var db = DatabaseConfigManager.CreateDbContext();
        if (!db.RoomTypes.Any(rt => rt.Id == roomTypeId))
            return OperationResult.Fail("Loại phòng không tồn tại.");

        var codeTrim = roomCode.Trim();
        var codeLower = codeTrim.ToLowerInvariant();
        var nameTrim = name.Trim();
        var nameLower = nameTrim.ToLowerInvariant();
        int currentId = id ?? 0;

        if (db.Rooms.Any(r => r.Id != currentId && r.RoomCode.ToLower() == codeLower))
            return OperationResult.Fail($"Mã phòng '{codeTrim}' đã tồn tại.");
        if (db.Rooms.Any(r => r.Id != currentId && r.Name.ToLower() == nameLower))
            return OperationResult.Fail($"Tên phòng '{nameTrim}' đã tồn tại.");

        bool isUpdate = id.HasValue && id.Value > 0;
        var safeAmenityCodes = amenityCodes ?? new List<string>();

        using var tx = db.Database.BeginTransaction();
        Room room;
        if (isUpdate)
        {
            var existing = db.Rooms
                .Include(r => r.RoomAmenities)
                .Include(r => r.RoomImages)
                .FirstOrDefault(r => r.Id == id!.Value);
            if (existing == null)
                return OperationResult.Fail("Không tìm thấy phòng cần cập nhật.");
            room = existing;
        }
        else
        {
            room = new Room { CreatedAt = DateTime.Now };
            db.Rooms.Add(room);
        }

        room.RoomCode = codeTrim;
        room.Name = nameTrim;
        room.RoomTypeId = roomTypeId;
        room.AreaM2 = Math.Max(10, areaM2);
        room.BedInfo = string.IsNullOrWhiteSpace(bedInfo) ? "1 giường Queen" : bedInfo.Trim();
        room.ViewDescription = string.IsNullOrWhiteSpace(viewDesc) ? "Tầm nhìn thành phố" : viewDesc.Trim();
        room.Description = string.IsNullOrWhiteSpace(description)
            ? $"{room.ViewDescription}. {room.BedInfo}, {room.AreaM2} m²."
            : description.Trim();
        room.MaxGuests = maxGuests;
        room.AllowPets = allowPets;
        room.PricePerNight = pricePerNight;
        room.Status = status == "HIDDEN" ? "HIDDEN" : (room.Status == "PENDING_PAYMENT" ? "PENDING_PAYMENT" : "ACTIVE");
        room.UpdatedAt = DateTime.Now;
        db.SaveChanges();

        // Update primary image
        var currentPrimary = db.RoomImages.FirstOrDefault(i => i.RoomId == room.Id && i.IsPrimary);
        var cleanImg = string.IsNullOrWhiteSpace(imageUrl) ? "photo-02.jpg" : imageUrl.Trim();
        if (currentPrimary != null)
        {
            currentPrimary.ImageUrl = cleanImg;
        }
        else
        {
            db.RoomImages.Add(new RoomImage { RoomId = room.Id, ImageUrl = cleanImg, IsPrimary = true, DisplayOrder = 1 });
        }

        // Update amenities
        var existingAmenities = db.RoomAmenities.Where(ra => ra.RoomId == room.Id).ToList();
        db.RoomAmenities.RemoveRange(existingAmenities);

        if (safeAmenityCodes.Count > 0)
        {
            var amenities = db.Amenities.Where(a => safeAmenityCodes.Contains(a.Code)).ToList();
            foreach (var a in amenities)
            {
                db.RoomAmenities.Add(new RoomAmenity { RoomId = room.Id, AmenityId = a.Id });
            }
        }

        db.SaveChanges();
        tx.Commit();

        return OperationResult.Ok(isUpdate ? "Đã lưu thay đổi thông tin phòng." : "Đã thêm phòng mới thành công.");
    }

    public OperationResult ToggleRoomVisibility(int roomId)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        ServiceHelpers.ExpireOverdueBookings(db);
        var room = db.Rooms.FirstOrDefault(r => r.Id == roomId);
        if (room == null) return OperationResult.Fail("Không tìm thấy phòng.");
        if (room.Status == "PENDING_PAYMENT")
            return OperationResult.Fail("Phòng đang chờ thanh toán, không thể ẩn ngay lúc này.");

        room.Status = room.Status == "ACTIVE" ? "HIDDEN" : "ACTIVE";
        room.UpdatedAt = DateTime.Now;
        db.SaveChanges();
        return OperationResult.Ok(room.Status == "ACTIVE" ? "Đã hiển thị phòng trên website." : "Đã ẩn phòng khỏi website.");
    }

    public OperationResult DeleteRoom(int roomId)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        var room = db.Rooms.FirstOrDefault(r => r.Id == roomId);
        if (room == null) return OperationResult.Fail("Không tìm thấy phòng.");

        if (db.BookingRooms.Any(br => br.RoomId == roomId))
            return OperationResult.Fail("Phòng này đã có lịch sử đơn đặt phòng nên không thể xóa vĩnh viễn. Bạn có thể chuyển sang trạng thái 'Ẩn'.");

        db.Rooms.Remove(room);
        db.SaveChanges();
        return OperationResult.Ok($"Đã xóa phòng {room.Name}.");
    }
}

public class BookingService
{
    public List<BookingSummaryDto> GetBookings(
        string? keyword = null,
        string? status = null,
        DateTime? checkInDate = null,
        int? roomId = null,
        long? userId = null)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        ServiceHelpers.ExpireOverdueBookings(db);
        var query = db.Bookings
            .Include(b => b.BookingRooms)
                .ThenInclude(br => br.Room)
                    .ThenInclude(r => r!.RoomImages)
            .AsQueryable();

        if (userId.HasValue)
            query = query.Where(b => b.UserId == userId.Value);

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(b => b.Status == status);

        if (checkInDate.HasValue)
        {
            var d = checkInDate.Value.Date;
            query = query.Where(b => b.CheckInDate == d);
        }

        if (roomId.HasValue && roomId.Value > 0)
            query = query.Where(b => b.BookingRooms.Any(br => br.RoomId == roomId.Value));

        var list = query.OrderByDescending(b => b.CheckInDate).ThenByDescending(b => b.Id).ToList();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim().ToLowerInvariant();
            var kwPhone = ServiceHelpers.NormalizePhone(keyword);
            list = list.Where(b =>
                b.BookingCode.ToLowerInvariant().Contains(kw) ||
                b.GuestName.ToLowerInvariant().Contains(kw) ||
                b.GuestPhone.ToLowerInvariant().Contains(kw) ||
                (!string.IsNullOrEmpty(kwPhone) && ServiceHelpers.NormalizePhone(b.GuestPhone).Contains(kwPhone))).ToList();
        }

        return list.Select(MapToSummaryDto).ToList();
    }

    public BookingSummaryDto? GetBookingByCodeOrId(string? code = null, long? id = null)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        ServiceHelpers.ExpireOverdueBookings(db);
        var query = db.Bookings
            .Include(b => b.BookingRooms)
                .ThenInclude(br => br.Room)
                    .ThenInclude(r => r!.RoomImages)
            .AsQueryable();

        Booking? bk = null;
        if (id.HasValue && id.Value > 0)
        {
            bk = query.FirstOrDefault(b => b.Id == id.Value);
        }
        else if (!string.IsNullOrWhiteSpace(code))
        {
            var normCode = code.Trim().ToLowerInvariant();
            bk = query.FirstOrDefault(b => b.BookingCode.ToLower() == normCode);
        }
        else
        {
            bk = query.OrderByDescending(b => b.Id).FirstOrDefault();
        }

        return bk == null ? null : MapToSummaryDto(bk);
    }

    private static BookingSummaryDto MapToSummaryDto(Booking b)
    {
        var br = b.BookingRooms.FirstOrDefault();
        var rm = br?.Room;
        var img = rm?.RoomImages.OrderByDescending(i => i.IsPrimary).FirstOrDefault()?.ImageUrl ?? "photo-03.jpg";
        var nights = Math.Max(1, (int)(b.CheckOutDate.Date - b.CheckInDate.Date).TotalDays);

        return new BookingSummaryDto
        {
            Id = b.Id,
            BookingCode = b.BookingCode,
            UserId = b.UserId,
            CustomerName = b.GuestName,
            CustomerPhone = b.GuestPhone,
            CustomerEmail = b.GuestEmail,
            CustomerCccd = b.GuestCccd ?? "",
            GuestDob = b.GuestDob,
            RoomId = rm?.Id ?? 0,
            RoomCode = rm?.RoomCode ?? "",
            RoomName = rm?.Name ?? "—",
            RoomImage = img,
            RoomMeta = rm != null ? $"{rm.ViewDescription} · {rm.AreaM2} m² · {rm.BedInfo}" : "",
            PricePerNight = br?.PricePerNight ?? (rm?.PricePerNight ?? 0),
            CheckInDate = b.CheckInDate,
            CheckOutDate = b.CheckOutDate,
            Nights = nights,
            Adults = b.Adults,
            Children = b.Children,
            Infants = b.Infants,
            Pets = b.Pets,
            TotalAmount = b.TotalAmount,
            PaymentOption = b.PaymentOption,
            DepositPercent = b.DepositPercent,
            DepositAmount = b.DepositAmount,
            PaidAmount = b.PaidAmount,
            RemainingAmount = Math.Max(0, b.TotalAmount - b.PaidAmount),
            Status = b.Status,
            ExpiresAt = b.ExpiresAt,
            RefundStatus = b.RefundStatus,
            CreatedAt = b.CreatedAt,
            CancelledAt = b.CancelledAt,
            CancelReason = b.CancelReason ?? ""
        };
    }

    public OperationResult<BookingSummaryDto> CreateBooking(
        long? userId,
        int roomId,
        DateTime checkIn,
        DateTime checkOut,
        byte adults,
        byte children,
        byte infants,
        byte pets,
        string guestName,
        string guestPhone,
        string guestEmail,
        string? guestCccd,
        DateTime? guestDob,
        string paymentOption,
        bool requireCccd = false)
    {
        var ci = checkIn.Date;
        var co = checkOut.Date;
        if (co <= ci)
            return OperationResult<BookingSummaryDto>.Fail("Ngày trả phòng phải sau ngày nhận phòng.");
        if (ci < DateTime.Today)
            return OperationResult<BookingSummaryDto>.Fail("Ngày nhận phòng không được nằm trong quá khứ.");
        if (string.IsNullOrWhiteSpace(guestName) || string.IsNullOrWhiteSpace(guestPhone) || string.IsNullOrWhiteSpace(guestEmail))
            return OperationResult<BookingSummaryDto>.Fail("Vui lòng nhập đầy đủ họ tên, số điện thoại và email.");

        var cleanCccd = ServiceHelpers.NormalizeCccd(guestCccd);
        if (requireCccd || !string.IsNullOrWhiteSpace(guestCccd))
        {
            if (!ServiceHelpers.IsValidCccd(cleanCccd))
                return OperationResult<BookingSummaryDto>.Fail("Vui lòng nhập số căn cước công dân hợp lệ (12 chữ số).");
        }

        var normEmail = ServiceHelpers.NormalizeEmail(guestEmail);
        var normPhone = ServiceHelpers.NormalizePhone(guestPhone);
        if (string.IsNullOrEmpty(normPhone))
            return OperationResult<BookingSummaryDto>.Fail("Số điện thoại không hợp lệ.");

        using var db = DatabaseConfigManager.CreateDbContext();
        ServiceHelpers.ExpireOverdueBookings(db);

        User? authUser = null;
        if (userId.HasValue && userId.Value > 0)
        {
            authUser = db.Users.FirstOrDefault(u => u.Id == userId.Value);
            if (authUser == null)
                return OperationResult<BookingSummaryDto>.Fail("Không tìm thấy tài khoản người dùng.");
            if (authUser.IsLocked)
                return OperationResult<BookingSummaryDto>.Fail("Tài khoản của bạn đã bị khóa. Vui lòng liên hệ quản trị viên.");
        }

        var room = db.Rooms.Include(r => r.RoomImages).FirstOrDefault(r => r.Id == roomId);
        if (room == null || room.Status == "HIDDEN")
            return OperationResult<BookingSummaryDto>.Fail("Phòng không tồn tại hoặc đang tạm ngưng nhận khách.");

        int effectiveAdults = Math.Max(1, (int)adults);
        int effectiveChildren = Math.Max(0, (int)children);
        int totalGuests = effectiveAdults + effectiveChildren;
        if (totalGuests > room.MaxGuests)
            return OperationResult<BookingSummaryDto>.Fail($"{room.Name} chỉ nhận tối đa {room.MaxGuests} khách (đơn có {totalGuests} khách).");

        if (pets > 0 && !room.AllowPets)
            return OperationResult<BookingSummaryDto>.Fail($"{room.Name} không cho phép mang theo thú cưng.");

        int nights = (int)(co - ci).TotalDays;
        decimal total = nights * room.PricePerNight;
        if (total <= 0)
            return OperationResult<BookingSummaryDto>.Fail("Tổng tiền đơn đặt phòng không hợp lệ.");

        string bookingCode;
        try
        {
            using var tx = db.Database.BeginTransaction();

            // Check room_nights clash inside transaction
            var clash = db.RoomNights
                .Include(rn => rn.Booking)
                .FirstOrDefault(rn => rn.RoomId == roomId && rn.StayDate >= ci && rn.StayDate < co && rn.Booking != null && rn.Booking.Status != "CANCELLED");

            if (clash != null)
                return OperationResult<BookingSummaryDto>.Fail($"Phòng {room.Name} đã có khách đặt trong khoảng ngày {clash.StayDate:dd/MM/yyyy} (Mã đơn: {clash.Booking!.BookingCode}). Vui lòng chọn ngày hoặc phòng khác.");

            // Resolve customer user if not logged in
            long finalUserId = userId ?? 0;
            if (finalUserId <= 0)
            {
                var existingUser = db.Users.FirstOrDefault(u =>
                    u.Email.ToLower() == normEmail ||
                    u.Phone.Replace(" ", "").Replace("-", "").Replace(".", "") == normPhone);
                if (existingUser != null)
                {
                    if (existingUser.IsLocked)
                        return OperationResult<BookingSummaryDto>.Fail("Tài khoản khách hàng này đã bị khóa. Không thể tạo đơn đặt phòng.");
                    if (string.IsNullOrWhiteSpace(existingUser.Cccd) && !string.IsNullOrEmpty(cleanCccd))
                    {
                        existingUser.Cccd = cleanCccd;
                        existingUser.UpdatedAt = DateTime.Now;
                    }
                    finalUserId = existingUser.Id;
                }
                else
                {
                    var guestUser = new User
                    {
                        FullName = guestName.Trim(),
                        Email = normEmail,
                        Phone = normPhone,
                        Cccd = string.IsNullOrEmpty(cleanCccd) ? null : cleanCccd,
                        DateOfBirth = guestDob,
                        PasswordHash = "123456",
                        Role = "CUSTOMER"
                    };
                    db.Users.Add(guestUser);
                    db.SaveChanges();
                    finalUserId = guestUser.Id;
                }
            }
            else if (authUser != null && string.IsNullOrWhiteSpace(authUser.Cccd) &&
                     !string.IsNullOrEmpty(cleanCccd) &&
                     string.Equals(ServiceHelpers.NormalizeEmail(authUser.Email), normEmail, StringComparison.Ordinal))
            {
                authUser.Cccd = cleanCccd;
                authUser.UpdatedAt = DateTime.Now;
            }

            var settings = db.SystemSettings.FirstOrDefault() ?? new SystemSetting();
            string opt = string.Equals(paymentOption, "DEPOSIT", StringComparison.OrdinalIgnoreCase) ? "DEPOSIT" : "FULL";
            decimal depAmt = opt == "DEPOSIT" ? Math.Ceiling(total * settings.DepositPercent / 100m) : 0m;
            decimal payNow = opt == "DEPOSIT" ? depAmt : total;

            int nextNum = 270001 + db.Bookings.Count() + 1;
            string code = $"HN-{nextNum}";
            while (db.Bookings.Any(b => b.BookingCode == code))
            {
                nextNum++;
                code = $"HN-{nextNum}";
            }

            var now = DateTime.Now;
            var bk = new Booking
            {
                BookingCode = code,
                UserId = finalUserId,
                GuestName = guestName.Trim(),
                GuestPhone = normPhone,
                GuestEmail = normEmail,
                GuestCccd = string.IsNullOrEmpty(cleanCccd) ? null : cleanCccd,
                GuestDob = guestDob,
                CheckInDate = ci,
                CheckOutDate = co,
                Adults = (byte)effectiveAdults,
                Children = (byte)effectiveChildren,
                Infants = infants,
                Pets = pets,
                TotalAmount = total,
                PaymentOption = opt,
                DepositPercent = settings.DepositPercent,
                DepositAmount = depAmt,
                PaidAmount = 0,
                Status = "PENDING_PAYMENT",
                ExpiresAt = now.AddMinutes(settings.HoldMinutes > 0 ? settings.HoldMinutes : 15),
                RefundStatus = "NONE",
                CreatedAt = now,
                UpdatedAt = now
            };
            db.Bookings.Add(bk);
            db.SaveChanges();

            db.BookingRooms.Add(new BookingRoom
            {
                BookingId = bk.Id,
                RoomId = room.Id,
                PricePerNight = room.PricePerNight
            });

            for (var d = ci; d < co; d = d.AddDays(1))
            {
                db.RoomNights.Add(new RoomNight
                {
                    RoomId = room.Id,
                    StayDate = d,
                    BookingId = bk.Id
                });
            }

            db.Payments.Add(new Payment
            {
                PaymentCode = ServiceHelpers.GenerateUniquePaymentCode(db),
                BookingId = bk.Id,
                Amount = payNow,
                Type = opt == "DEPOSIT" ? "DEPOSIT" : "FULL",
                Method = "BANK_TRANSFER",
                Status = "PENDING",
                Note = "Khách xác nhận chuyển khoản trên Web",
                CreatedAt = now
            });
            db.SaveChanges();
            tx.Commit();
            bookingCode = bk.BookingCode;
        }
        catch (DbUpdateException)
        {
            return OperationResult<BookingSummaryDto>.Fail("Phòng vừa được khách khác đặt trong khoảng thời gian này hoặc dữ liệu bị xung đột. Vui lòng thử lại.");
        }

        var summary = GetBookingByCodeOrId(bookingCode)!;
        return OperationResult<BookingSummaryDto>.Ok(summary, $"Đặt phòng thành công! Mã đơn của bạn là {bookingCode}.");
    }

    public OperationResult<BookingSummaryDto> StartBookingPayment(
        long userId,
        int roomId,
        DateTime checkIn,
        DateTime checkOut,
        byte adults,
        byte children,
        byte infants,
        byte pets,
        string guestName,
        string guestPhone,
        string guestEmail,
        string? guestCccd,
        DateTime? guestDob,
        string paymentOption)
    {
        var ci = checkIn.Date;
        var co = checkOut.Date;
        if (co <= ci)
            return OperationResult<BookingSummaryDto>.Fail("Ngày trả phòng phải sau ngày nhận phòng.");
        if (ci < DateTime.Today)
            return OperationResult<BookingSummaryDto>.Fail("Ngày nhận phòng không được nằm trong quá khứ.");
        if (string.IsNullOrWhiteSpace(guestName) || string.IsNullOrWhiteSpace(guestPhone) || string.IsNullOrWhiteSpace(guestEmail))
            return OperationResult<BookingSummaryDto>.Fail("Vui lòng nhập đầy đủ họ tên, số điện thoại và email.");

        var cleanCccd = ServiceHelpers.NormalizeCccd(guestCccd);
        if (!ServiceHelpers.IsValidCccd(cleanCccd))
            return OperationResult<BookingSummaryDto>.Fail("Vui lòng nhập số căn cước công dân hợp lệ (12 chữ số).");

        var normEmail = ServiceHelpers.NormalizeEmail(guestEmail);
        var normPhone = ServiceHelpers.NormalizePhone(guestPhone);
        if (string.IsNullOrEmpty(normPhone))
            return OperationResult<BookingSummaryDto>.Fail("Số điện thoại không hợp lệ.");

        using var db = DatabaseConfigManager.CreateDbContext();
        ServiceHelpers.ExpireOverdueBookings(db);

        var authUser = db.Users.FirstOrDefault(u => u.Id == userId);
        if (authUser == null)
            return OperationResult<BookingSummaryDto>.Fail("Không tìm thấy tài khoản người dùng.");
        if (authUser.IsLocked)
            return OperationResult<BookingSummaryDto>.Fail("Tài khoản của bạn đã bị khóa. Vui lòng liên hệ quản trị viên.");

        var room = db.Rooms.Include(r => r.RoomImages).FirstOrDefault(r => r.Id == roomId);
        if (room == null || room.Status == "HIDDEN")
            return OperationResult<BookingSummaryDto>.Fail("Phòng không tồn tại hoặc đang tạm ngưng nhận khách.");

        int effectiveAdults = Math.Max(1, (int)adults);
        int effectiveChildren = Math.Max(0, (int)children);
        int totalGuests = effectiveAdults + effectiveChildren;
        if (totalGuests > room.MaxGuests)
            return OperationResult<BookingSummaryDto>.Fail($"{room.Name} chỉ nhận tối đa {room.MaxGuests} khách (đơn có {totalGuests} khách).");

        if (pets > 0 && !room.AllowPets)
            return OperationResult<BookingSummaryDto>.Fail($"{room.Name} không cho phép mang theo thú cưng.");

        int nights = (int)(co - ci).TotalDays;
        decimal total = nights * room.PricePerNight;
        if (total <= 0)
            return OperationResult<BookingSummaryDto>.Fail("Tổng tiền đơn đặt phòng không hợp lệ.");

        string bookingCode;
        try
        {
            using var tx = db.Database.BeginTransaction();

            var settings = db.SystemSettings.FirstOrDefault() ?? new SystemSetting();
            int holdMinutes = settings.HoldMinutes > 0 ? settings.HoldMinutes : 15;
            string opt = string.Equals(paymentOption, "DEPOSIT", StringComparison.OrdinalIgnoreCase) ? "DEPOSIT" : "FULL";
            decimal depAmt = opt == "DEPOSIT" ? Math.Ceiling(total * settings.DepositPercent / 100m) : 0m;
            var now = DateTime.Now;

            if (string.IsNullOrWhiteSpace(authUser.Cccd) &&
                string.Equals(ServiceHelpers.NormalizeEmail(authUser.Email), normEmail, StringComparison.Ordinal))
            {
                authUser.Cccd = cleanCccd;
                authUser.UpdatedAt = now;
            }

            // Reuse same user's exact active 15-minute checkout hold if they reopen or change payment option
            var ownHold = db.Bookings
                .Include(b => b.BookingRooms)
                .FirstOrDefault(b =>
                    b.UserId == userId &&
                    b.Status == "PENDING_PAYMENT" &&
                    b.ExpiresAt != null &&
                    b.ExpiresAt >= now &&
                    b.CheckInDate == ci &&
                    b.CheckOutDate == co &&
                    b.BookingRooms.Any(br => br.RoomId == roomId));

            if (ownHold != null)
            {
                ownHold.GuestName = guestName.Trim();
                ownHold.GuestPhone = normPhone;
                ownHold.GuestEmail = normEmail;
                ownHold.GuestCccd = cleanCccd;
                ownHold.GuestDob = guestDob;
                ownHold.Adults = (byte)effectiveAdults;
                ownHold.Children = (byte)effectiveChildren;
                ownHold.Infants = infants;
                ownHold.Pets = pets;
                ownHold.TotalAmount = total;
                ownHold.PaymentOption = opt;
                ownHold.DepositPercent = settings.DepositPercent;
                ownHold.DepositAmount = depAmt;
                ownHold.UpdatedAt = now;

                room.Status = "PENDING_PAYMENT";
                room.UpdatedAt = now;

                db.SaveChanges();
                tx.Commit();
                bookingCode = ownHold.BookingCode;
            }
            else
            {
                var clash = db.RoomNights
                    .Include(rn => rn.Booking)
                    .FirstOrDefault(rn => rn.RoomId == roomId && rn.StayDate >= ci && rn.StayDate < co && rn.Booking != null && rn.Booking.Status != "CANCELLED");

                if (clash != null)
                {
                    if (clash.Booking!.Status == "PENDING_PAYMENT" && clash.Booking.ExpiresAt != null)
                        return OperationResult<BookingSummaryDto>.Fail($"Phòng {room.Name} đang có khách giữ chỗ chờ thanh toán trong khoảng ngày {clash.StayDate:dd/MM/yyyy}. Vui lòng thử lại sau ít phút hoặc chọn phòng/ngày khác.");

                    return OperationResult<BookingSummaryDto>.Fail($"Phòng {room.Name} đã có khách đặt trong khoảng ngày {clash.StayDate:dd/MM/yyyy} (Mã đơn: {clash.Booking.BookingCode}). Vui lòng chọn ngày hoặc phòng khác.");
                }

                int nextNum = 270001 + db.Bookings.Count() + 1;
                string code = $"HN-{nextNum}";
                while (db.Bookings.Any(b => b.BookingCode == code))
                {
                    nextNum++;
                    code = $"HN-{nextNum}";
                }

                var bk = new Booking
                {
                    BookingCode = code,
                    UserId = userId,
                    GuestName = guestName.Trim(),
                    GuestPhone = normPhone,
                    GuestEmail = normEmail,
                    GuestCccd = cleanCccd,
                    GuestDob = guestDob,
                    CheckInDate = ci,
                    CheckOutDate = co,
                    Adults = (byte)effectiveAdults,
                    Children = (byte)effectiveChildren,
                    Infants = infants,
                    Pets = pets,
                    TotalAmount = total,
                    PaymentOption = opt,
                    DepositPercent = settings.DepositPercent,
                    DepositAmount = depAmt,
                    PaidAmount = 0,
                    Status = "PENDING_PAYMENT",
                    ExpiresAt = now.AddMinutes(holdMinutes),
                    RefundStatus = "NONE",
                    CreatedAt = now,
                    UpdatedAt = now
                };
                db.Bookings.Add(bk);
                db.SaveChanges();

                db.BookingRooms.Add(new BookingRoom
                {
                    BookingId = bk.Id,
                    RoomId = room.Id,
                    PricePerNight = room.PricePerNight
                });

                for (var d = ci; d < co; d = d.AddDays(1))
                {
                    db.RoomNights.Add(new RoomNight
                    {
                        RoomId = room.Id,
                        StayDate = d,
                        BookingId = bk.Id
                    });
                }

                room.Status = "PENDING_PAYMENT";
                room.UpdatedAt = now;

                db.SaveChanges();
                tx.Commit();
                bookingCode = bk.BookingCode;
            }
        }
        catch (DbUpdateException)
        {
            return OperationResult<BookingSummaryDto>.Fail("Phòng vừa được khách khác giữ chỗ hoặc đặt trong khoảng thời gian này. Vui lòng thử lại.");
        }

        var summary = GetBookingByCodeOrId(bookingCode)!;
        return OperationResult<BookingSummaryDto>.Ok(summary, $"Đã giữ phòng {room.Name} ở trạng thái đang chờ thanh toán (Mã đơn: {bookingCode}).");
    }

    public OperationResult<BookingSummaryDto> ConfirmCustomerTransfer(long bookingId, long userId)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        ServiceHelpers.ExpireOverdueBookings(db);

        var actor = db.Users.FirstOrDefault(u => u.Id == userId);
        if (actor == null)
            return OperationResult<BookingSummaryDto>.Fail("Không tìm thấy tài khoản người dùng.");
        if (actor.IsLocked)
            return OperationResult<BookingSummaryDto>.Fail("Tài khoản của bạn đã bị khóa. Vui lòng liên hệ quản trị viên.");

        var bk = db.Bookings
            .Include(b => b.BookingRooms)
            .Include(b => b.Payments)
            .FirstOrDefault(b => b.Id == bookingId);

        if (bk == null)
            return OperationResult<BookingSummaryDto>.Fail("Không tìm thấy đơn đặt phòng.");

        bool isStaffOrAdmin = actor.Role == "ADMIN" || actor.Role == "STAFF";
        if (!isStaffOrAdmin && bk.UserId != userId)
            return OperationResult<BookingSummaryDto>.Fail("Bạn không có quyền xác nhận thanh toán cho đơn đặt phòng này.");

        if (bk.Status == "CANCELLED")
            return OperationResult<BookingSummaryDto>.Fail("Đơn đặt phòng đã hết thời gian 15 phút giữ chỗ hoặc đã bị hủy. Vui lòng đặt lại.");

        if (bk.Status == "WAITING_CONFIRMATION")
            return OperationResult<BookingSummaryDto>.Fail("Đơn đặt phòng này đã gửi xác nhận thanh toán và đang chờ quản lý xác nhận.");

        if (bk.Status != "PENDING_PAYMENT")
            return OperationResult<BookingSummaryDto>.Fail("Đơn đặt phòng không ở trạng thái đang chờ thanh toán.");

        if (string.IsNullOrWhiteSpace(bk.GuestCccd) || !ServiceHelpers.IsValidCccd(bk.GuestCccd))
            return OperationResult<BookingSummaryDto>.Fail("Đơn đặt phòng thiếu số căn cước công dân hợp lệ (12 chữ số).");

        var now = DateTime.Now;
        using var tx = db.Database.BeginTransaction();

        bk.Status = "WAITING_CONFIRMATION";
        bk.ExpiresAt = null;
        bk.UpdatedAt = now;

        decimal payNow = bk.PaymentOption == "DEPOSIT" && bk.DepositAmount > 0 ? bk.DepositAmount : bk.TotalAmount;
        if (!bk.Payments.Any(p => p.Status == "PENDING" && p.Type != "REFUND"))
        {
            db.Payments.Add(new Payment
            {
                PaymentCode = ServiceHelpers.GenerateUniquePaymentCode(db),
                BookingId = bk.Id,
                Amount = payNow,
                Type = bk.PaymentOption == "DEPOSIT" ? "DEPOSIT" : "FULL",
                Method = "BANK_TRANSFER",
                Status = "PENDING",
                Note = "Khách xác nhận chuyển khoản trên Web",
                CreatedAt = now
            });
        }

        db.SaveChanges();

        foreach (var br in bk.BookingRooms)
            ServiceHelpers.SyncRoomPendingPaymentStatus(db, br.RoomId);

        db.SaveChanges();
        tx.Commit();

        var summary = GetBookingByCodeOrId(id: bk.Id)!;
        return OperationResult<BookingSummaryDto>.Ok(summary, $"Đã ghi nhận xác nhận thanh toán đơn {bk.BookingCode}. Đơn đang ở trạng thái Chờ xác nhận.");
    }

    public OperationResult UpdateBookingScheduleOrRoom(long bookingId, DateTime newCheckIn, DateTime newCheckOut, int newRoomId)
    {
        var ci = newCheckIn.Date;
        var co = newCheckOut.Date;
        if (co <= ci)
            return OperationResult.Fail("Ngày trả phòng phải sau ngày nhận phòng.");
        if (co < DateTime.Today)
            return OperationResult.Fail("Ngày trả phòng không được nằm trong quá khứ.");

        using var db = DatabaseConfigManager.CreateDbContext();
        ServiceHelpers.ExpireOverdueBookings(db);

        var bk = db.Bookings
            .Include(b => b.BookingRooms)
            .Include(b => b.RoomNights)
            .Include(b => b.Payments)
            .FirstOrDefault(b => b.Id == bookingId);

        if (bk == null)
            return OperationResult.Fail("Không tìm thấy đơn đặt phòng.");

        if (bk.Status == "CANCELLED" || bk.Status == "COMPLETED")
            return OperationResult.Fail("Không thể sửa đơn đã hủy hoặc đã hoàn thành.");

        if (ci < DateTime.Today && ci != bk.CheckInDate.Date)
            return OperationResult.Fail("Không thể đổi sang ngày nhận phòng đã qua.");

        var newRoom = db.Rooms.FirstOrDefault(r => r.Id == newRoomId);
        if (newRoom == null || newRoom.Status == "HIDDEN")
            return OperationResult.Fail("Phòng mới không tồn tại hoặc đang bị ẩn.");

        int currentRoomId = bk.BookingRooms.FirstOrDefault()?.RoomId ?? 0;
        bool changedRoom = currentRoomId != newRoomId;

        if (bk.Adults + bk.Children > newRoom.MaxGuests)
            return OperationResult.Fail($"{newRoom.Name} chỉ nhận tối đa {newRoom.MaxGuests} người, đơn này có {bk.Adults + bk.Children} khách.");

        if (bk.Pets > 0 && !newRoom.AllowPets)
            return OperationResult.Fail($"{newRoom.Name} không cho phép mang thú cưng.");

        int nights = (int)(co - ci).TotalDays;
        decimal newTotal = nights * newRoom.PricePerNight;
        if (newTotal <= 0)
            return OperationResult.Fail("Tổng tiền phòng mới không hợp lệ.");

        if (newTotal < bk.PaidAmount)
            return OperationResult.Fail($"Tổng tiền mới ({newTotal:N0} ₫) thấp hơn số tiền khách đã thanh toán ({bk.PaidAmount:N0} ₫). Không thể giảm tổng tiền xuống thấp hơn số tiền đã thu.");

        try
        {
            using var tx = db.Database.BeginTransaction();

            // Check clash in bookings / room_nights excluding current booking
            var clashBooking = db.Bookings
                .Include(b => b.BookingRooms)
                .FirstOrDefault(b =>
                    b.Id != bk.Id &&
                    b.Status != "CANCELLED" &&
                    b.BookingRooms.Any(br => br.RoomId == newRoomId) &&
                    b.CheckInDate < co &&
                    ci < b.CheckOutDate);

            if (clashBooking != null)
            {
                return OperationResult.Fail(changedRoom
                    ? $"Không thể đổi phòng: {newRoom.Name} đã có đơn {clashBooking.BookingCode} ({clashBooking.CheckInDate:dd/MM/yyyy} – {clashBooking.CheckOutDate:dd/MM/yyyy}) trùng ngày nhận phòng."
                    : $"Không thể đổi ngày: ngày mới trùng lịch với đơn {clashBooking.BookingCode} ({clashBooking.CheckInDate:dd/MM/yyyy} – {clashBooking.CheckOutDate:dd/MM/yyyy}).");
            }

            // Update schedule & room_nights atomically inside transaction
            db.RoomNights.RemoveRange(bk.RoomNights);
            db.BookingRooms.RemoveRange(bk.BookingRooms);
            db.SaveChanges();

            bk.CheckInDate = ci;
            bk.CheckOutDate = co;
            bk.TotalAmount = newTotal;
            if (bk.PaymentOption == "DEPOSIT")
                bk.DepositAmount = Math.Ceiling(bk.TotalAmount * bk.DepositPercent / 100m);
            bk.UpdatedAt = DateTime.Now;

            db.BookingRooms.Add(new BookingRoom
            {
                BookingId = bk.Id,
                RoomId = newRoom.Id,
                PricePerNight = newRoom.PricePerNight
            });

            for (var d = ci; d < co; d = d.AddDays(1))
            {
                db.RoomNights.Add(new RoomNight
                {
                    RoomId = newRoom.Id,
                    StayDate = d,
                    BookingId = bk.Id
                });
            }

            // Reconcile pending or balance payment
            var pendingPay = db.Payments.FirstOrDefault(p => p.BookingId == bk.Id && p.Status == "PENDING");
            if (bk.PaidAmount == 0)
            {
                if (pendingPay != null)
                {
                    pendingPay.Amount = bk.PaymentOption == "DEPOSIT" ? bk.DepositAmount : newTotal;
                }
            }
            else if (newTotal > bk.PaidAmount)
            {
                decimal remainingDelta = newTotal - bk.PaidAmount;
                if (pendingPay != null)
                {
                    pendingPay.Amount = remainingDelta;
                }
                else if (bk.Status == "CONFIRMED" || bk.Status == "CHECKED_IN")
                {
                    db.Payments.Add(new Payment
                    {
                        PaymentCode = ServiceHelpers.GenerateUniquePaymentCode(db),
                        BookingId = bk.Id,
                        Amount = remainingDelta,
                        Type = "BALANCE",
                        Method = "BANK_TRANSFER",
                        Status = "PENDING",
                        Note = $"Chênh lệch sau khi cập nhật đơn {bk.BookingCode}",
                        CreatedAt = DateTime.Now
                    });
                }
            }
            else if (pendingPay != null)
            {
                pendingPay.Status = "CANCELLED";
            }

            db.SaveChanges();
            tx.Commit();
        }
        catch (DbUpdateException)
        {
            return OperationResult.Fail("Không thể cập nhật đơn do trùng lịch phòng hoặc lỗi dữ liệu. Vui lòng thử lại.");
        }

        return OperationResult.Ok($"Đã cập nhật đơn {bk.BookingCode} thành công.");
    }

    public OperationResult<BookingSummaryDto> RescheduleBookingByCustomer(long bookingId, long userId, DateTime newCheckIn, DateTime newCheckOut)
    {
        int currentRoomId;
        var ci = newCheckIn.Date;
        var co = newCheckOut.Date;

        using (var db = DatabaseConfigManager.CreateDbContext())
        {
            ServiceHelpers.ExpireOverdueBookings(db);

            var actor = db.Users.FirstOrDefault(u => u.Id == userId);
            if (actor == null)
                return OperationResult<BookingSummaryDto>.Fail("Không tìm thấy tài khoản người dùng.");
            if (actor.IsLocked)
                return OperationResult<BookingSummaryDto>.Fail("Tài khoản của bạn đã bị khóa. Vui lòng liên hệ quản trị viên.");

            var bk = db.Bookings
                .Include(b => b.BookingRooms)
                    .ThenInclude(br => br.Room)
                .FirstOrDefault(b => b.Id == bookingId);
            if (bk == null)
                return OperationResult<BookingSummaryDto>.Fail("Không tìm thấy đơn đặt phòng.");

            bool isStaffOrAdmin = actor.Role == "ADMIN" || actor.Role == "STAFF";
            if (!isStaffOrAdmin && bk.UserId != userId)
                return OperationResult<BookingSummaryDto>.Fail("Bạn không có quyền đổi lịch cho đơn đặt phòng này.");

            if (bk.Status == "CHECKED_IN")
                return OperationResult<BookingSummaryDto>.Fail("Không thể đổi lịch khi đơn đang lưu trú (đã nhận phòng).");

            if (bk.Status == "CANCELLED" || bk.Status == "COMPLETED")
                return OperationResult<BookingSummaryDto>.Fail("Không thể đổi lịch cho đơn đã hủy hoặc đã trả phòng.");

            var settings = db.SystemSettings.FirstOrDefault() ?? new SystemSetting();
            int requiredHours = settings.ChangeCancelHours > 0 ? settings.ChangeCancelHours : 24;
            var checkIn14h = bk.CheckInDate.Date.AddHours(14);
            double hoursUntilCheckIn = (checkIn14h - DateTime.Now).TotalHours;
            if (hoursUntilCheckIn < requiredHours)
                return OperationResult<BookingSummaryDto>.Fail($"Không được đổi lịch! Chỉ được phép đổi lịch trước {requiredHours} giờ so với giờ nhận phòng (14:00 ngày {bk.CheckInDate:dd/MM/yyyy}).");

            if (co <= ci)
                return OperationResult<BookingSummaryDto>.Fail("Ngày trả phòng phải sau ngày nhận phòng.");
            if (ci < DateTime.Today)
                return OperationResult<BookingSummaryDto>.Fail("Ngày nhận phòng mới không được nằm trong quá khứ.");
            if (ci == bk.CheckInDate.Date && co == bk.CheckOutDate.Date)
                return OperationResult<BookingSummaryDto>.Fail("Ngày nhận và trả phòng mới trùng với lịch hiện tại.");

            currentRoomId = bk.BookingRooms.FirstOrDefault()?.RoomId ?? 0;
            if (currentRoomId <= 0)
                return OperationResult<BookingSummaryDto>.Fail("Không tìm thấy thông tin phòng của đơn đặt phòng.");

            var clashNight = db.RoomNights
                .Include(rn => rn.Booking)
                .Where(rn =>
                    rn.RoomId == currentRoomId &&
                    rn.BookingId != bk.Id &&
                    rn.StayDate >= ci &&
                    rn.StayDate < co &&
                    rn.Booking != null &&
                    rn.Booking.Status != "CANCELLED")
                .OrderBy(rn => rn.StayDate)
                .FirstOrDefault();

            if (clashNight != null)
            {
                string roomName = bk.BookingRooms.FirstOrDefault()?.Room?.Name ?? "Phòng đã chọn";
                return OperationResult<BookingSummaryDto>.Fail(
                    $"{roomName} không còn trống vào ngày {clashNight.StayDate:dd/MM/yyyy}. Vui lòng chọn khoảng ngày khác.");
            }
        }

        var upd = UpdateBookingScheduleOrRoom(bookingId, ci, co, currentRoomId);
        if (!upd.Success)
            return OperationResult<BookingSummaryDto>.Fail(upd.Message);

        var summary = GetBookingByCodeOrId(id: bookingId)!;
        return OperationResult<BookingSummaryDto>.Ok(
            summary,
            $"Đã đổi lịch đơn {summary.BookingCode} sang {ci:dd/MM/yyyy} – {co:dd/MM/yyyy} thành công!");
    }

    public OperationResult AdvanceBookingStatus(long bookingId, string targetStatus)
    {
        if (string.IsNullOrWhiteSpace(targetStatus))
            return OperationResult.Fail("Trạng thái đích không hợp lệ.");

        var target = targetStatus.Trim().ToUpperInvariant();
        if (target != "CHECKED_IN" && target != "COMPLETED")
            return OperationResult.Fail($"Không hỗ trợ chuyển trực tiếp sang trạng thái '{targetStatus}'.");

        using var db = DatabaseConfigManager.CreateDbContext();
        var bk = db.Bookings
            .Include(b => b.BookingRooms)
            .Include(b => b.Payments)
            .FirstOrDefault(b => b.Id == bookingId);
        if (bk == null)
            return OperationResult.Fail("Không tìm thấy đơn đặt phòng.");

        bool isValidTransition = (bk.Status, target) switch
        {
            ("PENDING_PAYMENT", "CHECKED_IN") => true,
            ("WAITING_CONFIRMATION", "CHECKED_IN") => true,
            ("CONFIRMED", "CHECKED_IN") => true,
            ("CHECKED_IN", "COMPLETED") => true,
            _ => false
        };

        if (!isValidTransition)
            return OperationResult.Fail($"Không thể chuyển đơn từ '{BookingSummaryDto.ToVietnameseStatus(bk.Status)}' sang '{BookingSummaryDto.ToVietnameseStatus(target)}'.");

        var now = DateTime.Now;
        using var tx = db.Database.BeginTransaction();

        if (target == "COMPLETED" && bk.TotalAmount > bk.PaidAmount)
        {
            decimal unpaid = bk.TotalAmount - bk.PaidAmount;
            var pendingPayments = bk.Payments
                .Where(p => p.Status == "PENDING" && p.Type != "REFUND")
                .OrderBy(p => p.CreatedAt)
                .ThenBy(p => p.Id)
                .ToList();

            foreach (var p in pendingPayments)
            {
                if (unpaid <= 0)
                {
                    p.Status = "CANCELLED";
                    continue;
                }

                if (p.Amount <= unpaid)
                {
                    p.Status = "CONFIRMED";
                    p.ConfirmedAt = now;
                    bk.PaidAmount += p.Amount;
                    unpaid -= p.Amount;
                }
                else
                {
                    p.Amount = unpaid;
                    p.Status = "CONFIRMED";
                    p.ConfirmedAt = now;
                    bk.PaidAmount += unpaid;
                    unpaid = 0;
                }
            }

            if (unpaid > 0)
            {
                db.Payments.Add(new Payment
                {
                    PaymentCode = ServiceHelpers.GenerateUniquePaymentCode(db),
                    BookingId = bk.Id,
                    Amount = unpaid,
                    Type = bk.PaidAmount > 0 ? "BALANCE" : "FULL",
                    Method = "CASH",
                    Status = "CONFIRMED",
                    Note = $"Thu phần còn lại khi hoàn tất đơn {bk.BookingCode}",
                    ConfirmedAt = now,
                    CreatedAt = now
                });
                bk.PaidAmount += unpaid;
            }

            bk.PaidAmount = bk.TotalAmount;
        }

        bk.Status = target;
        bk.ExpiresAt = null;
        bk.UpdatedAt = now;
        db.SaveChanges();

        foreach (var br in bk.BookingRooms)
            ServiceHelpers.SyncRoomPendingPaymentStatus(db, br.RoomId);
        db.SaveChanges();

        tx.Commit();

        return OperationResult.Ok($"Đã chuyển trạng thái đơn {bk.BookingCode} sang '{BookingSummaryDto.ToVietnameseStatus(target)}'.");
    }

    public OperationResult CancelBooking(long bookingId, long? cancelledByUserId = null, string? reason = null)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        var bk = db.Bookings
            .Include(b => b.BookingRooms)
            .Include(b => b.RoomNights)
            .Include(b => b.Payments)
            .FirstOrDefault(b => b.Id == bookingId);

        if (bk == null)
            return OperationResult.Fail("Không tìm thấy đơn đặt phòng.");

        if (cancelledByUserId.HasValue)
        {
            var actor = db.Users.FirstOrDefault(u => u.Id == cancelledByUserId.Value);
            if (actor == null)
                return OperationResult.Fail("Không tìm thấy tài khoản thực hiện hủy đơn.");
            if (actor.IsLocked)
                return OperationResult.Fail("Tài khoản của bạn đã bị khóa.");

            bool isStaffOrAdmin = actor.Role == "ADMIN" || actor.Role == "STAFF";
            if (!isStaffOrAdmin && bk.UserId != cancelledByUserId.Value)
                return OperationResult.Fail("Bạn không có quyền hủy đơn đặt phòng này.");
        }

        if (bk.Status == "CANCELLED" || bk.Status == "COMPLETED")
            return OperationResult.Fail("Đơn này đã hủy hoặc đã hoàn thành.");

        if (bk.Status == "CHECKED_IN")
            return OperationResult.Fail("Không thể hủy đơn khi khách đã nhận phòng (CHECKED_IN).");

        var settings = db.SystemSettings.FirstOrDefault() ?? new SystemSetting();
        var checkIn14h = bk.CheckInDate.Date.AddHours(14);
        double hoursUntilCheckIn = (checkIn14h - DateTime.Now).TotalHours;

        bk.Status = "CANCELLED";
        bk.CancelledAt = DateTime.Now;
        bk.CancelledBy = cancelledByUserId;
        bk.CancelReason = string.IsNullOrWhiteSpace(reason) ? "Khách liên hệ hủy đơn" : reason.Trim();

        if (bk.PaidAmount > 0)
        {
            bk.RefundStatus = hoursUntilCheckIn >= settings.ChangeCancelHours ? "WAITING_REFUND" : "NO_REFUND";
        }
        else
        {
            bk.RefundStatus = "NONE";
        }

        // Release room nights so other guests can book
        db.RoomNights.RemoveRange(bk.RoomNights);

        // Cancel pending payments
        foreach (var p in bk.Payments.Where(p => p.Status == "PENDING"))
        {
            p.Status = "CANCELLED";
        }

        bk.ExpiresAt = null;
        bk.UpdatedAt = DateTime.Now;
        db.SaveChanges();

        foreach (var br in bk.BookingRooms)
            ServiceHelpers.SyncRoomPendingPaymentStatus(db, br.RoomId);
        db.SaveChanges();

        string msg = bk.RefundStatus == "WAITING_REFUND"
            ? $"Đã hủy đơn {bk.BookingCode} (trước {settings.ChangeCancelHours}h nhận phòng). Cần hoàn tiền {bk.PaidAmount:N0} ₫ cho khách."
            : $"Đã hủy đơn {bk.BookingCode}.";
        return OperationResult.Ok(msg);
    }
}

public class PaymentService
{
    public List<PaymentSummaryDto> GetPayments(bool onlyPending = false)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        var query = db.Payments
            .Include(p => p.Booking)
            .AsQueryable();

        if (onlyPending)
            query = query.Where(p => p.Status == "PENDING");

        var list = query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).ToList();

        return list.Select(p => new PaymentSummaryDto
        {
            Id = p.Id,
            PaymentCode = string.IsNullOrWhiteSpace(p.PaymentCode) ? $"GD-{p.Id}" : p.PaymentCode,
            BookingId = p.BookingId,
            BookingCode = p.Booking?.BookingCode ?? "—",
            CustomerName = p.Booking?.GuestName ?? "—",
            CustomerPhone = p.Booking?.GuestPhone ?? "—",
            Amount = p.Type == "REFUND" ? -Math.Abs(p.Amount) : p.Amount,
            Type = p.Type,
            Method = p.Method,
            Status = p.Status,
            CreatedAt = p.CreatedAt,
            ConfirmedAt = p.ConfirmedAt
        }).ToList();
    }

    public OperationResult SubmitRemainingPayment(long bookingId, long? userId = null)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        ServiceHelpers.ExpireOverdueBookings(db);

        var bk = db.Bookings
            .Include(b => b.Payments)
            .FirstOrDefault(b => b.Id == bookingId);
        if (bk == null)
            return OperationResult.Fail("Không tìm thấy đơn đặt phòng.");

        if (userId.HasValue)
        {
            var actor = db.Users.FirstOrDefault(u => u.Id == userId.Value);
            if (actor == null)
                return OperationResult.Fail("Không tìm thấy tài khoản người dùng.");
            if (actor.IsLocked)
                return OperationResult.Fail("Tài khoản của bạn đã bị khóa. Vui lòng liên hệ quản trị viên.");

            bool isStaffOrAdmin = actor.Role == "ADMIN" || actor.Role == "STAFF";
            if (!isStaffOrAdmin && bk.UserId != userId.Value)
                return OperationResult.Fail("Bạn không có quyền thanh toán cho đơn đặt phòng này.");
        }

        if (bk.Status == "CANCELLED" || bk.Status == "COMPLETED")
            return OperationResult.Fail("Đơn đặt phòng đã hủy hoặc đã hoàn thành, không thể thanh toán thêm.");

        decimal remaining = bk.TotalAmount - bk.PaidAmount;
        if (remaining <= 0)
            return OperationResult.Fail("Đơn đặt phòng này đã được thanh toán đủ.");

        if (bk.Payments.Any(p => p.Status == "PENDING"))
            return OperationResult.Fail("Đơn đặt phòng này đang có giao dịch chờ xác nhận.");

        db.Payments.Add(new Payment
        {
            PaymentCode = ServiceHelpers.GenerateUniquePaymentCode(db),
            BookingId = bk.Id,
            Amount = remaining,
            Type = bk.PaidAmount > 0 ? "BALANCE" : "FULL",
            Method = "BANK_TRANSFER",
            Status = "PENDING",
            Note = $"Thanh toán phần còn lại đơn {bk.BookingCode}",
            CreatedAt = DateTime.Now
        });

        db.SaveChanges();
        return OperationResult.Ok($"Đã gửi xác nhận thanh toán phần còn lại ({remaining:N0} ₫) cho đơn {bk.BookingCode}.");
    }

    public OperationResult ConfirmPayment(long paymentId, long? staffUserId = null)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        ServiceHelpers.ExpireOverdueBookings(db);

        var payment = db.Payments
            .Include(p => p.Booking)
                .ThenInclude(b => b!.BookingRooms)
            .FirstOrDefault(p => p.Id == paymentId);
        if (payment == null)
            return OperationResult.Fail("Không tìm thấy giao dịch thanh toán.");

        if (payment.Type == "REFUND")
            return OperationResult.Fail("Không thể dùng chức năng xác nhận thanh toán cho giao dịch hoàn tiền.");
        if (payment.Status == "CONFIRMED")
            return OperationResult.Fail("Giao dịch này đã được xác nhận trước đó.");
        if (payment.Status == "FAILED")
            return OperationResult.Fail("Giao dịch này đã thất bại, không thể xác nhận.");
        if (payment.Status == "CANCELLED" || payment.Booking?.Status == "CANCELLED")
            return OperationResult.Fail("Giao dịch hoặc đơn đặt phòng này đã bị hủy, không thể xác nhận.");

        if (staffUserId.HasValue && !db.Users.Any(u => u.Id == staffUserId.Value))
            return OperationResult.Fail("Không tìm thấy tài khoản nhân viên xác nhận.");

        payment.Status = "CONFIRMED";
        payment.ConfirmedBy = staffUserId;
        payment.ConfirmedAt = DateTime.Now;

        if (payment.Booking != null)
        {
            payment.Booking.PaidAmount = Math.Min(payment.Booking.TotalAmount, payment.Booking.PaidAmount + payment.Amount);
            if (payment.Booking.Status == "PENDING_PAYMENT" || payment.Booking.Status == "WAITING_CONFIRMATION")
            {
                payment.Booking.Status = "CONFIRMED";
                payment.Booking.ExpiresAt = null;
            }
            payment.Booking.UpdatedAt = DateTime.Now;
        }

        db.SaveChanges();

        if (payment.Booking != null)
        {
            foreach (var br in payment.Booking.BookingRooms)
                ServiceHelpers.SyncRoomPendingPaymentStatus(db, br.RoomId);
            db.SaveChanges();
        }

        return OperationResult.Ok($"Đã xác nhận thanh toán đơn {payment.Booking?.BookingCode}.");
    }

    public OperationResult ConfirmRefund(long bookingId, long? staffUserId = null)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        var bk = db.Bookings.FirstOrDefault(b => b.Id == bookingId);
        if (bk == null)
            return OperationResult.Fail("Không tìm thấy đơn đặt phòng.");

        if (bk.Status != "CANCELLED" || bk.RefundStatus != "WAITING_REFUND")
            return OperationResult.Fail("Đơn này không nằm trong trạng thái chờ hoàn tiền.");

        if (bk.PaidAmount <= 0)
            return OperationResult.Fail("Đơn đặt phòng này không có số tiền đã thanh toán để hoàn.");

        if (staffUserId.HasValue && !db.Users.Any(u => u.Id == staffUserId.Value))
            return OperationResult.Fail("Không tìm thấy tài khoản nhân viên xác nhận hoàn tiền.");

        bk.RefundStatus = "REFUNDED";
        bk.UpdatedAt = DateTime.Now;

        db.Payments.Add(new Payment
        {
            PaymentCode = ServiceHelpers.GenerateUniquePaymentCode(db),
            BookingId = bk.Id,
            Amount = bk.PaidAmount,
            Type = "REFUND",
            Method = "BANK_TRANSFER",
            Status = "CONFIRMED",
            Note = $"Hoàn tiền đơn hủy {bk.BookingCode}",
            ConfirmedBy = staffUserId,
            ConfirmedAt = DateTime.Now,
            CreatedAt = DateTime.Now
        });

        db.SaveChanges();
        return OperationResult.Ok($"Đã xác nhận hoàn tiền {bk.PaidAmount:N0} ₫ cho đơn {bk.BookingCode}.");
    }
}

public class UserService
{
    public List<User> GetCustomers(string? keyword = null)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        var query = db.Users
            .Include(u => u.Bookings)
            .Where(u => u.Role == "CUSTOMER")
            .AsQueryable();

        var list = query.OrderByDescending(u => u.CreatedAt).ToList();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim().ToLowerInvariant();
            var kwPhone = ServiceHelpers.NormalizePhone(keyword);
            list = list.Where(u =>
                u.FullName.ToLowerInvariant().Contains(kw) ||
                u.Phone.ToLowerInvariant().Contains(kw) ||
                (!string.IsNullOrEmpty(kwPhone) && ServiceHelpers.NormalizePhone(u.Phone).Contains(kwPhone)) ||
                u.Email.ToLowerInvariant().Contains(kw)).ToList();
        }
        return list;
    }

    public List<User> GetStaffMembers(string? keyword = null)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        var list = db.Users
            .Where(u => u.Role == "ADMIN" || u.Role == "STAFF")
            .OrderBy(u => u.Id)
            .ToList();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim().ToLowerInvariant();
            var kwPhone = ServiceHelpers.NormalizePhone(keyword);
            list = list.Where(u =>
                u.FullName.ToLowerInvariant().Contains(kw) ||
                (u.StaffPosition ?? "").ToLowerInvariant().Contains(kw) ||
                u.Phone.ToLowerInvariant().Contains(kw) ||
                (!string.IsNullOrEmpty(kwPhone) && ServiceHelpers.NormalizePhone(u.Phone).Contains(kwPhone)) ||
                u.Email.ToLowerInvariant().Contains(kw)).ToList();
        }
        return list;
    }

    public OperationResult SaveStaff(
        long? id,
        string fullName,
        string staffPosition,
        string phone,
        string email,
        DateTime hireDate,
        string? password = null)
    {
        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(email))
            return OperationResult.Fail("Họ tên, số điện thoại và email không được để trống.");

        string? cleanPassword = string.IsNullOrWhiteSpace(password) ? null : password.Trim();
        if (cleanPassword != null && cleanPassword.Length < 6)
            return OperationResult.Fail("Mật khẩu phải có ít nhất 6 ký tự.");

        var normEmail = ServiceHelpers.NormalizeEmail(email);
        var normPhone = ServiceHelpers.NormalizePhone(phone);
        if (string.IsNullOrEmpty(normPhone))
            return OperationResult.Fail("Số điện thoại không hợp lệ.");

        var cleanPosition = (staffPosition ?? string.Empty).Trim();
        string newRole = cleanPosition == "Quản lý" ? "ADMIN" : "STAFF";
        bool isUpdate = id.HasValue && id.Value > 0;
        long currentId = id ?? 0;

        using var db = DatabaseConfigManager.CreateDbContext();
        if (db.Users.Any(u => u.Id != currentId && u.Email.ToLower() == normEmail))
            return OperationResult.Fail("Email này đã tồn tại trên hệ thống.");
        if (db.Users.Any(u => u.Id != currentId && u.Phone.Replace(" ", "").Replace("-", "").Replace(".", "") == normPhone))
            return OperationResult.Fail("Số điện thoại này đã tồn tại trên hệ thống.");

        User staff;
        if (isUpdate)
        {
            var existing = db.Users.FirstOrDefault(u => u.Id == id!.Value);
            if (existing == null)
                return OperationResult.Fail("Không tìm thấy nhân viên.");

            if (existing.Role == "CUSTOMER")
                return OperationResult.Fail("Không thể chỉnh sửa tài khoản khách hàng bằng chức năng quản lý nhân viên.");

            if (existing.Role == "ADMIN" && !existing.IsLocked && newRole != "ADMIN")
            {
                int otherActiveAdmins = db.Users.Count(u => u.Id != existing.Id && u.Role == "ADMIN" && !u.IsLocked);
                if (otherActiveAdmins == 0)
                    return OperationResult.Fail("Không thể hạ quyền tài khoản Quản trị viên (ADMIN) đang hoạt động cuối cùng của hệ thống.");
            }

            staff = existing;
        }
        else
        {
            staff = new User
            {
                PasswordHash = cleanPassword ?? "123456",
                IsLocked = false,
                CreatedAt = DateTime.Now
            };
            db.Users.Add(staff);
        }

        staff.FullName = fullName.Trim();
        staff.StaffPosition = cleanPosition;
        staff.Role = newRole;
        staff.Phone = normPhone;
        staff.Email = normEmail;
        staff.HireDate = hireDate.Date;
        if (cleanPassword != null)
            staff.PasswordHash = cleanPassword;
        staff.UpdatedAt = DateTime.Now;

        db.SaveChanges();
        return OperationResult.Ok(isUpdate ? "Đã lưu thông tin nhân viên." : "Đã thêm nhân viên mới (mật khẩu mặc định: 123456).");
    }

    public OperationResult ToggleUserLock(long userId)
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        var user = db.Users.FirstOrDefault(u => u.Id == userId);
        if (user == null) return OperationResult.Fail("Không tìm thấy tài khoản.");

        if (!user.IsLocked && user.Role == "ADMIN")
        {
            int otherActiveAdmins = db.Users.Count(u => u.Id != user.Id && u.Role == "ADMIN" && !u.IsLocked);
            if (otherActiveAdmins == 0)
                return OperationResult.Fail("Không thể khóa tài khoản Quản trị viên (ADMIN) đang hoạt động cuối cùng của hệ thống.");
        }

        user.IsLocked = !user.IsLocked;
        user.UpdatedAt = DateTime.Now;
        db.SaveChanges();

        return OperationResult.Ok(user.IsLocked ? $"Đã khóa tài khoản {user.FullName}." : $"Đã mở khóa tài khoản {user.FullName}.");
    }
}

public class SystemService
{
    public SystemSetting GetSettings()
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        return db.SystemSettings.FirstOrDefault() ?? new SystemSetting();
    }

    public OperationResult SaveSettings(string bankName, string accountNumber, string accountHolder, string contactPhone, byte depositPercent, string? qrUrl = null, long? updatedBy = null)
    {
        if (string.IsNullOrWhiteSpace(bankName) || string.IsNullOrWhiteSpace(accountNumber) ||
            string.IsNullOrWhiteSpace(accountHolder) || string.IsNullOrWhiteSpace(contactPhone))
            return OperationResult.Fail("Vui lòng nhập đầy đủ thông tin ngân hàng và số điện thoại liên hệ.");

        if (depositPercent < 1 || depositPercent > 100)
            return OperationResult.Fail("Tỷ lệ đặt cọc phải nằm trong khoảng 1% – 100%.");

        using var db = DatabaseConfigManager.CreateDbContext();
        if (updatedBy.HasValue && !db.Users.Any(u => u.Id == updatedBy.Value))
            return OperationResult.Fail("Không tìm thấy tài khoản người dùng cập nhật cấu hình.");

        var setting = db.SystemSettings.FirstOrDefault(s => s.Id == 1);
        if (setting == null)
        {
            setting = new SystemSetting { Id = 1 };
            db.SystemSettings.Add(setting);
        }

        setting.BankName = bankName.Trim();
        setting.BankAccountNumber = accountNumber.Trim();
        setting.BankAccountHolder = accountHolder.Trim();
        setting.ContactPhone = contactPhone.Trim();
        setting.DepositPercent = depositPercent;
        if (!string.IsNullOrWhiteSpace(qrUrl))
            setting.QrCodeUrl = qrUrl.Trim();
        setting.UpdatedBy = updatedBy;
        setting.UpdatedAt = DateTime.Now;

        db.SaveChanges();
        return OperationResult.Ok("Đã lưu cấu hình hệ thống thành công.");
    }

    public OperationResult ResetDefaultSettings()
    {
        return SaveSettings("MB Bank", "0708670042", "Võ Văn Việt", "0795443500", 30, "assets/images/payment-qr.svg");
    }

    public DashboardStatsDto GetDashboardStats()
    {
        using var db = DatabaseConfigManager.CreateDbContext();
        var bookings = db.Bookings.ToList();
        var rooms = db.Rooms.ToList();
        var payments = db.Payments.ToList();
        var now = DateTime.Now;

        var waitingRefundBookingIds = bookings
            .Where(b => b.Status == "CANCELLED" && b.RefundStatus == "WAITING_REFUND")
            .Select(b => b.Id)
            .ToHashSet();

        decimal totalRev = bookings
            .Where(b => b.Status != "CANCELLED" || b.RefundStatus == "NO_REFUND")
            .Sum(b => b.PaidAmount);

        decimal monthRev = payments
            .Where(p => p.Status == "CONFIRMED" &&
                        !waitingRefundBookingIds.Contains(p.BookingId) &&
                        (p.ConfirmedAt ?? p.CreatedAt).Month == now.Month &&
                        (p.ConfirmedAt ?? p.CreatedAt).Year == now.Year)
            .Sum(p => p.Type == "REFUND" ? -Math.Abs(p.Amount) : p.Amount);

        if (monthRev < 0)
            monthRev = 0;

        return new DashboardStatsDto
        {
            TotalRooms = rooms.Count,
            ActiveRooms = rooms.Count(r => r.Status != "HIDDEN"),
            TotalBookings = bookings.Count,
            PendingBookings = bookings.Count(b => b.Status == "PENDING_PAYMENT" || b.Status == "WAITING_CONFIRMATION"),
            ConfirmedBookings = bookings.Count(b => b.Status == "CONFIRMED"),
            CheckedInBookings = bookings.Count(b => b.Status == "CHECKED_IN"),
            CompletedBookings = bookings.Count(b => b.Status == "COMPLETED"),
            CancelledBookings = bookings.Count(b => b.Status == "CANCELLED"),
            PendingPaymentsCount = payments.Count(p => p.Status == "PENDING"),
            TotalRevenue = totalRev,
            MonthlyRevenue = monthRev,
            TotalCustomers = db.Users.Count(u => u.Role == "CUSTOMER"),
            TotalStaff = db.Users.Count(u => u.Role == "ADMIN" || u.Role == "STAFF")
        };
    }
}
