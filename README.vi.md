<p align="center">
  <img src="assets/banner.png" alt="Discord Presence cho Jellyfin, với card mẫu của phim, tập phim đang tạm dừng và bài hát" width="820">
</p>

<p align="center"><a href="README.md">English</a> · <b>Tiếng Việt</b></p>

Plugin Jellyfin hiển thị nội dung bạn đang xem và nghe trên hồ sơ Discord. Plugin chạy trên server nên dùng được với mọi client có báo trạng thái phát, kể cả điện thoại và TV. Bạn không cần mở Discord.

## Tính năng

- **Phim, phim bộ, nhạc, sách nói và Live TV**, mỗi loại có bố cục riêng
- **Poster và ảnh bìa** vẫn hiện dù server chỉ truy cập được trong nhà
- **Thanh tiến trình**, và bộ đếm thời gian khi tạm dừng
- **Link và nút bấm** tới IMDb, TMDB, MusicBrainz, Spotify hoặc YouTube Music
- **Thiết lập riêng cho từng người**: ẩn thư viện, bỏ qua client, đổi nội dung chữ và xem trước
- **Có sẵn trong menu người dùng** của giao diện web Jellyfin, ngay dưới Profile
- **Không cần user token**: chỉ cần xác nhận một mã ngắn trên discord.com

## Cài đặt

1. Trong Jellyfin, mở **Dashboard → Plugins → Repositories** và thêm:

   ```
   https://raw.githubusercontent.com/phucdtt22-work/jellyfin-discord-presence/main/manifest.json
   ```

2. Cài **Discord Presence** từ Catalog rồi khởi động lại Jellyfin.
3. [Tạo Discord app của riêng bạn](#tạo-discord-app) và nhập ID tại **Dashboard → Plugins → Discord Presence**.
4. Tải lại Jellyfin trên trình duyệt rồi chọn **Discord Presence** trong menu người dùng, ngay dưới **Profile**. Bạn cũng có thể mở `https://địa-chỉ-jellyfin/DiscordPresence`.
5. Bấm **Connect Discord** và xác nhận mã.

Phát thử một nội dung, card sẽ hiện sau vài giây. Chỉ admin cần làm bước 1 đến 3. Mỗi người tự kết nối tài khoản của mình, bắt đầu từ bước 4.

Nếu không thấy gì, hãy bật chia sẻ hoạt động trong Discord tại **Settings → Activity Privacy**.

## Tạo Discord app

Mỗi server dùng một app riêng nên không ai phụ thuộc vào app của người khác. Việc này mất khoảng 5 phút và chỉ làm một lần.

1. Tạo một Team trong [Discord Developer Portal](https://discord.com/developers/teams).
2. Tạo một [application](https://discord.com/developers/applications) thuộc Team đó. Người dùng sẽ thấy tên app khi kết nối.
3. Trong **OAuth2**, bật **Public Client** rồi lưu. Không cần Redirect URL.
4. Trong **Discord Social SDK → Getting Started**, điền form rồi gửi.
5. Sao chép **Application ID** ở **General Information**.

ID này là thông tin công khai. Đừng chia sẻ client secret hay bot token, và đừng nhập chúng vào plugin.

## Cần biết

- Admin của server sở hữu Discord app và tự chịu trách nhiệm tuân thủ điều khoản của Discord.
- Quyền mà Discord yêu cầu bao gồm cả danh sách bạn bè, vì không có quyền nào hẹp hơn. Plugin không đọc danh sách này.
- Token được lưu trên server Jellyfin và đã mã hóa. Khóa nằm trên cùng server, nên cách này không chặn được người đã kiểm soát server. Xem [SECURITY.md](SECURITY.md).
- API đặt activity mà plugin dùng không có trong tài liệu chính thức của Discord, nên có thể thay đổi hoặc ngừng hoạt động.

Xem [README tiếng Anh](README.md) để biết cách đổi nội dung chữ và xử lý sự cố.
