# Backend readiness D2 - role and permission mutation security

- Baseline: 4e80abaefd3f357863c120790ec6b142945627bd (D1 PR #126 merged).
- Reviewed RoleService, UserService, PermissionService, UsersController, RolesController and WebStaffController. Users.Manage is owner-only. Staff permissions are scoped and effective permissions are read per request from persisted roles and direct overrides, with deny taking precedence.
- Existing production authorization and business rules are unchanged. Added API regression coverage for role changes affecting two active staff tokens, role assignment and removal, direct denies and clearing overrides, web grants and removal, reserved/cross-scope permission rejection, and rejected privilege mutations by desktop and web staff even with a deliberately invalid persisted owner-only grant.
- Rejected mixed permission updates and invalid role assignments retain the previously effective permissions. Owner-only and cross-application permission boundaries remain enforced.
- Tests use real persisted sessions and reuse access tokens. No production database or migration changes. Resource-level ownership and branch isolation remain for separate review.

## Release regression tests

- Architecture: 13/13 passed; 0 failed, 0 skipped.
- Unit: 435/435 passed; 0 failed, 0 skipped.
- Integration: 1161/1161 passed; 0 failed, 0 skipped.
- Permission mutation focused cases: 7/7 passed (included in the full integration count).
