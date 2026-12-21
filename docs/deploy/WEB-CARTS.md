# Web carts and favorites

- `GET /api/v1/store/cart` returns the current cart with its version. On HTTPS the server issues a guest cookie if a visitor needs a session. Keep the cookie through sign-in so the customer can review the guest cart.
- `PUT /api/v1/store/cart/items/{id}` sets the quantity for a published listing variant. `DELETE /api/v1/store/cart/items/{id}` removes the line. Send `X-Client-Type: web` with guest mutations. For a signed-in customer send a store customer bearer token.
- `GET /api/v1/store/cart/suggestions` returns related public products and excludes products already in the cart.
- After sign-in, call `GET /api/v1/store/cart/merge` with the customer bearer and guest cookie. Show both carts to the customer. On approval, send `POST /api/v1/store/cart/merge` with `confirm: true`, `guestVersion` and `accountVersion` copied from the preview. An account without a saved cart has a null version. A successful merge sums matching quantities and retains the merged guest cart for replay. On conflict, fetch a fresh preview and let the customer adjust the cart before confirming again.
- `GET /api/v1/store/me/favorites` lists the signed-in customer's published favorites. `POST /api/v1/store/me/favorites` accepts a `listingId`. `DELETE /api/v1/store/me/favorites/{id}` removes that listing from the account.
- Cart prices and availability reflect the current public catalog and sellable branch stock. Checkout revalidates the cart. Opening, editing and merging a cart do not reserve stock.
