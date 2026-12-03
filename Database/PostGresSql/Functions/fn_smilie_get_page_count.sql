-- Total number of smilies matching the same search as fn_smilie_get_page.

DROP FUNCTION IF EXISTS public.fn_smilie_get_page_count(text);

CREATE FUNCTION public.fn_smilie_get_page_count(p_search TEXT)
RETURNS BIGINT
LANGUAGE sql
STABLE
AS $$
    SELECT COUNT(*)
    FROM public.smilies AS s
    WHERE p_search IS NULL OR p_search = ''
       OR s.code ILIKE '%' || REPLACE(REPLACE(REPLACE(p_search, '\', '\'), '%', '\%'), '_', '\_') || '%' ESCAPE '\'
       OR s.description ILIKE '%' || REPLACE(REPLACE(REPLACE(p_search, '\', '\'), '%', '\%'), '_', '\_') || '%' ESCAPE '\';
$$;
