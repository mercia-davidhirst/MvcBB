/*
    Enables the citext extension, used by the Users table so that
    username/email lookups and uniqueness are case-insensitive without every
    query needing an explicit LOWER(...) - matching the app's use of
    StringComparison.OrdinalIgnoreCase in IUserRepository.
*/

CREATE EXTENSION IF NOT EXISTS citext;

/*
    Enables the pg_trgm extension, used by the trigram index on posts.content
    (ix_posts_content_trgm, see 04_posts.sql) so searching inside posts does
    not read every post. It is a "trusted" extension, so the database owner can
    create it without being a superuser.
*/

CREATE EXTENSION IF NOT EXISTS pg_trgm;
