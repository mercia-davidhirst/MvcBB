-- Matches ISmilieRepository.GetPage(string? search, int skip, int take) -
-- the admin Manage Smilies list. Filters by code or description
-- (case-insensitive, literal text - % _ \ in the search are not wildcards),
-- lists alphabetically by description then code, and paginates in SQL.

DROP FUNCTION IF EXISTS public.fn_smilie_get_page(text, integer, integer);

CREATE FUNCTION public.fn_smilie_get_page(
    p_search TEXT,
    p_skip INTEGER,
    p_take INTEGER
)
RETURNS SETOF public.smilies
LANGUAGE sql
STABLE
AS $$
    SELECT s.*
    FROM public.smilies AS s
    WHERE p_search IS NULL OR p_search = ''
       OR s.code ILIKE '%' || REPLACE(REPLACE(REPLACE(p_search, '\', '\'), '%', '\%'), '_', '\_') || '%' ESCAPE '\'
       OR s.description ILIKE '%' || REPLACE(REPLACE(REPLACE(p_search, '\', '\'), '%', '\%'), '_', '\_') || '%' ESCAPE '\'
    ORDER BY LOWER(s.description), LOWER(s.code), s.id
    OFFSET p_skip LIMIT p_take;
$$;
