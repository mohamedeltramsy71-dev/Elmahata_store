# Web checkout quotes

After reading the cart, POST its base64 version to /api/v1/store/checkout/quote. Supply either an owned saved address ID or inline delivery details. Use the guest cookie and X-Client-Type: web for guest requests, or the customer bearer token for signed-in requests.

The server resolves the branch, carrier and active governorate tariff. The preview returns available extras. Send an extra listing variant ID explicitly to select one. Signed-in customers can supply a coupon and use /api/v1/store/me/coupons to see current assigned coupons. Distribution continues through the existing staff coupon API.

A saved preview expires after 15 minutes. POST /api/v1/store/checkout/quote/{id}/validate to check it for changes to the cart, availability, shipping, pricing or saved address. A conflict requires a fresh preview. Checkout preview holds neither stock nor benefits.
