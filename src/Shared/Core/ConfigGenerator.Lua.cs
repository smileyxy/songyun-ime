// Fast Rime Lua pre-filter and tool wrappers emitted into UserData\lua for performance presets.
using System;
using System.IO;
using System.Text;

namespace RimeWeaselSuite
{
    public static partial class ConfigGenerator
    {
        public static void EnsureSuiteLuaScripts(string userDataDir)
        {
            if (string.IsNullOrWhiteSpace(userDataDir)) return;
            string luaDir = Path.Combine(userDataDir, "lua");
            if (!Directory.Exists(luaDir))
            {
                Directory.CreateDirectory(luaDir);
            }

            WriteLuaScriptUtf8Lf(Path.Combine(luaDir, "suite_select_char.lua"),
@"-- Managed by Rime Weasel OneClick Suite: zero-loss fast keycode pre-filter for select_character
local M = {}

function M.init(env)
    local cfg = env.engine.schema.config
    local k1 = cfg:get_string(""key_binder/select_first_character"")
    local k2 = cfg:get_string(""key_binder/select_last_character"")
    env.disabled = (not k1 or k1 == """") and (not k2 or k2 == """")
    if k1 == ""bracketleft"" and k2 == ""bracketright"" then
        env.fast_kc = true
        env.kc1 = 0x5b
        env.kc2 = 0x5d
    elseif k1 == ""comma"" and k2 == ""period"" then
        env.fast_kc = true
        env.kc1 = 0x2c
        env.kc2 = 0x2e
    elseif k1 == ""minus"" and k2 == ""equal"" then
        env.fast_kc = true
        env.kc1 = 0x2d
        env.kc2 = 0x3d
    else
        env.fast_kc = false
    end
end

function M.func(key, env)
    if env.disabled or key:release() then return 2 end
    if env.fast_kc then
        local kc = key.keycode
        if kc ~= env.kc1 and kc ~= env.kc2 then return 2 end
    end
    if not env.engine.context:has_menu() then return 2 end
    if not env.mod then
        local m = require(""select_character"")
        env.sub_env = { engine = env.engine, name_space = ""select_character"" }
        if m.init then m.init(env.sub_env) end
        env.mod = m
    end
    return env.mod.func(key, env.sub_env)
end

return M
");

            WriteLuaScriptUtf8Lf(Path.Combine(luaDir, "suite_fast_translator.lua"),
@"-- Managed by Rime Weasel OneClick Suite: unified utility translator with lazy loading & light GC
local M = {}

local function get_bool_default(cfg, path, def)
    local v = cfg:get_bool(path)
    if v == nil then return def end
    return v
end

local function get_pattern_first_byte(cfg, path, fallbackByte)
    local pat = cfg:get_string(path)
    if not pat or pat == """" then return fallbackByte end
    local ch = pat:sub(1, 1)
    if ch == ""^"" then ch = pat:sub(2, 2) end
    if not ch or ch == """" then return fallbackByte end
    return string.byte(ch, 1) or fallbackByte
end

function M.init(env)
    local cfg = env.engine.schema.config
    env.en_date = get_bool_default(cfg, ""suite_tools/date_enabled"", true)
    env.en_time = get_bool_default(cfg, ""suite_tools/time_enabled"", true)
    env.en_week = get_bool_default(cfg, ""suite_tools/week_enabled"", true)
    env.en_lunar = get_bool_default(cfg, ""suite_tools/lunar_enabled"", true)
    env.en_number = get_bool_default(cfg, ""suite_tools/number_enabled"", true)
    env.en_calc = get_bool_default(cfg, ""suite_tools/calc_enabled"", true)
    env.en_uuid = get_bool_default(cfg, ""suite_tools/uuid_enabled"", true)
    env.en_unicode = get_bool_default(cfg, ""suite_tools/unicode_enabled"", true)

    local d = cfg:get_string(""date_translator/date"") or ""rq""
    local t = cfg:get_string(""date_translator/time"") or ""sj""
    local w = cfg:get_string(""date_translator/week"") or ""xq""
    local dt = cfg:get_string(""date_translator/datetime"") or ""dt""
    local ts = cfg:get_string(""date_translator/timestamp"") or ""ts""
    local dz = cfg:get_string(""date_translator/datezh"") or ""rqzh""
    local de = cfg:get_string(""date_translator/dateen"") or ""rqen""
    local dk = {}
    if env.en_date then
        dk[d] = true
        dk[dt] = true
        dk[dz] = true
        dk[de] = true
    end
    if env.en_time then
        dk[t] = true
        dk[ts] = true
    end
    if env.en_week then
        dk[w] = true
    end
    env.date_keys = dk

    env.lunar_key = cfg:get_string(""lunar"") or ""nl""
    env.uuid_key = cfg:get_string(""uuid"") or ""uuid""
    env.lunar_b1 = get_pattern_first_byte(cfg, ""recognizer/patterns/gregorian_to_lunar"", 78)
    env.unicode_b1 = get_pattern_first_byte(cfg, ""recognizer/patterns/unicode"", 85)
    env.number_b1 = get_pattern_first_byte(cfg, ""recognizer/patterns/number"", 82)

    local calc_prefix = cfg:get_string(""calculator/prefix"") or ""cC""
    env.calc_prefix = calc_prefix
    env.calc_b1 = string.byte(calc_prefix, 1) or 99
    env.calc_len = #calc_prefix
    env.gc_cnt = 0
end

function M.func(input, seg, env)
    local gc = env.gc_cnt + 1
    if gc >= 64 then
        gc = 0
        collectgarbage(""step"", 1)
    end
    env.gc_cnt = gc

    if not input or input == """" then return end

    if env.date_keys[input] then
        if not env.date_mod then
            local m = require(""date_translator"")
            env.date_env = { engine = env.engine, name_space = ""date_translator"" }
            if m.init then m.init(env.date_env) end
            env.date_mod = m
        end
        env.date_mod.func(input, seg, env.date_env)
        return
    end

    if env.en_uuid and input == env.uuid_key then
        if not env.uuid_mod then
            local m = require(""uuid"")
            env.uuid_env = { engine = env.engine, name_space = ""uuid"" }
            if m.init then m.init(env.uuid_env) end
            env.uuid_mod = m
        end
        env.uuid_mod.func(input, seg, env.uuid_env)
        return
    end

    local b1 = string.byte(input, 1)
    if env.en_lunar and (input == env.lunar_key or (b1 == env.lunar_b1 and seg:has_tag(""gregorian_to_lunar""))) then
        if not env.lunar_mod then
            local m = require(""lunar"")
            env.lunar_env = { engine = env.engine, name_space = ""lunar"" }
            if m.init then m.init(env.lunar_env) end
            env.lunar_mod = m
        end
        env.lunar_mod.func(input, seg, env.lunar_env)
        return
    end

    if env.en_unicode and b1 == env.unicode_b1 and seg:has_tag(""unicode"") then
        if not env.unicode_fn then
            env.unicode_fn = require(""unicode"")
            env.unicode_env = { engine = env.engine, name_space = ""unicode"" }
        end
        env.unicode_fn(input, seg, env.unicode_env)
        return
    end

    if env.en_number and b1 == env.number_b1 and seg:has_tag(""number"") then
        if not env.number_fn then
            env.number_fn = require(""number_translator"")
            env.number_env = { engine = env.engine, name_space = ""number"" }
        end
        env.number_fn(input, seg, env.number_env)
        return
    end

    if env.en_calc and b1 == env.calc_b1 and #input > env.calc_len and seg:has_tag(""calculator"") then
        if not env.calc_mod then
            local m = require(""calc_translator"")
            env.calc_env = { engine = env.engine, name_space = ""calculator"" }
            if m.init then m.init(env.calc_env) end
            env.calc_mod = m
        end
        env.calc_mod.func(input, seg, env.calc_env)
        return
    end
end

return M
");

            WriteLuaScriptUtf8Lf(Path.Combine(luaDir, "suite_corrector.lua"),
@"-- Managed by Rime Weasel OneClick Suite: prefix-indexed segment-slice corrector wrapper
local M = {}

function M.init(env)
    local orig = require(""corrector"")
    local se = { engine = env.engine, name_space = ""corrector"" }
    orig.init(se)
    env.corrections = orig.corrections or {}
    env.style = orig.style or ""{comment}""
    local cfg = env.engine.schema.config
    env.keep_comment = cfg:get_bool(""translator/keep_comments"")
    local delimiter = cfg:get_string(""speller/delimiter"")
    if delimiter and #delimiter > 0 and delimiter:sub(1, 1) ~= "" "" then
        env.delimiter = delimiter:sub(1, 1)
    end
    local p3 = {}
    local p4 = {}
    for k, _ in pairs(env.corrections) do
        local flat = k:gsub("" "", """")
        local n = #flat
        if n == 3 then
            p3[flat] = true
        elseif n >= 4 then
            p4[flat:sub(1, 4)] = true
        end
    end
    env.prefixes3 = p3
    env.prefixes4 = p4
end

function M.tags_match(seg, env)
    if not seg:has_tag(""abc"") then return false end
    local raw = env.engine.context.input:sub(seg.start + 1, seg._end)
    if raw:find(""'"", 1, true) then raw = raw:gsub(""'"", """") end
    if raw:find(""v"", 1, true) then raw = raw:gsub(""([jqxy])v"", ""%1u"") end
    local len = #raw
    if len < 3 then return false end
    if len == 3 then return env.prefixes3[raw] == true end
    return env.prefixes4[raw:sub(1, 4)] == true or env.prefixes3[raw:sub(1, 3)] == true
end

function M.func(input, env)
    local cor = env.corrections
    local style = env.style
    local keep = env.keep_comment
    local delim = env.delimiter
    for cand in input:iter() do
        local c = nil
        local p = cand.preedit
        if p and p ~= """" then
            c = cor[p]
            if not c and p:find(""'"", 1, true) then
                c = cor[p:gsub(""'"", "" "")]
            end
            if not c and delim and p:find(delim, 1, true) then
                c = cor[p:gsub(delim, "" "")]
            end
        end
        local cmt = cand.comment
        local pinyin = cmt and cmt:match(""^［(.-)］$"") or nil
        if not c and pinyin and #pinyin > 0 then
            local k2 = delim and pinyin:gsub(delim, "" "") or pinyin
            if k2:find(""'"", 1, true) then k2 = k2:gsub(""'"", "" "") end
            c = cor[k2]
        end
        if c and cand.text == c.text then
            cand:get_genuine().comment = string.gsub(style, ""{comment}"", c.comment)
        elseif pinyin and #pinyin > 0 then
            if keep then
                cand:get_genuine().comment = string.gsub(style, ""{comment}"", pinyin)
            else
                cand:get_genuine().comment = """"
            end
        end
        yield(cand)
    end
end

return M
");

            WriteLuaScriptUtf8Lf(Path.Combine(luaDir, "suite_autocap.lua"),
@"-- Managed by Rime Weasel OneClick Suite: uppercase fast-skip wrapper for autocap_filter
local M = {}

function M.tags_match(seg, env)
    local code = env.engine.context.input
    if #code < 2 then return false end
    local b = string.byte(code, 1)
    return b >= 65 and b <= 90
end

function M.func(input, env)
    local fn = env.fn
    if not fn then
        fn = require(""autocap_filter"")
        env.fn = fn
    end
    return fn(input, env)
end

return M
");

            WriteLuaScriptUtf8Lf(Path.Combine(luaDir, "suite_v_filter.lua"),
@"-- Managed by Rime Weasel OneClick Suite: two-char v-mode fast-skip wrapper for v_filter
local M = {}

function M.tags_match(seg, env)
    local code = env.engine.context.input
    return #code == 2 and string.byte(code, 1) == 118
end

function M.func(input, env)
    local fn = env.fn
    if not fn then
        fn = require(""v_filter"")
        env.fn = fn
    end
    return fn(input, env)
end

return M
");

            WriteLuaScriptUtf8Lf(Path.Combine(luaDir, "suite_pin_cand.lua"),
@"-- Managed by Rime Weasel OneClick Suite: exact-segment tags_match wrapper for pin_cand_filter
local M = {}

function M.init(env)
    local m = require(""pin_cand_filter"")
    env.sub_env = { engine = env.engine, name_space = ""pin_cand_filter"" }
    if m.init then m.init(env.sub_env) end
    env.mod = m
    env.pin_cands = env.sub_env.pin_cands
end

function M.tags_match(seg, env)
    if not env.pin_cands or not seg:has_tag(""abc"") then return false end
    local raw = env.engine.context.input:sub(seg.start + 1, seg._end)
    if raw:find(""'"", 1, true) then raw = raw:gsub(""'"", """") end
    if env.pin_cands[raw] ~= nil then return true end
    if raw:find(""v"", 1, true) and env.pin_cands[raw:gsub(""([jqxy])v"", ""%1u"")] ~= nil then return true end
    return false
end

function M.func(input, env)
    return env.mod.func(input, env.sub_env)
end

return M
");

            WriteLuaScriptUtf8Lf(Path.Combine(luaDir, "suite_long_word.lua"),
@"-- Managed by Rime Weasel OneClick Suite: zero-loss early-exit wrapper for long_word_filter
local M = {}

function M.init(env)
    local cfg = env.engine.schema.config
    env.count = cfg:get_int(""long_word_filter/count"") or 2
    env.idx = cfg:get_int(""long_word_filter/idx"") or 4
end

function M.tags_match(seg, env)
    if not seg:has_tag(""abc"") then return false end
    local len = seg._end - seg.start
    return len >= 2 and len <= 6
end

function M.func(input, env)
    local l = {}
    local firstWordLength = 0
    local done = 0
    local i = 1
    local count = env.count or 2
    local idx = env.idx or 4
    for cand in input:iter() do
        local leng = utf8.len(cand.text) or 0
        if firstWordLength < 1 then
            firstWordLength = leng
            if firstWordLength > 1 then
                yield(cand)
                for rem in input:iter() do
                    yield(rem)
                end
                return
            end
        end
        if i < idx then
            i = i + 1
            yield(cand)
        elseif leng <= firstWordLength or cand.text:find(""[%a%d]"") then
            table.insert(l, cand)
        else
            yield(cand)
            done = done + 1
        end
        if done == count or #l > 50 then
            break
        end
    end
    for _, cand in ipairs(l) do
        yield(cand)
    end
    for cand in input:iter() do
        yield(cand)
    end
end

return M
");

            WriteLuaScriptUtf8Lf(Path.Combine(luaDir, "suite_reduce_en.lua"),
@"-- Managed by Rime Weasel OneClick Suite: O(1) lookup wrapper for reduce_english_filter
local M = {}

function M.init(env)
    local m = require(""reduce_english_filter"")
    env.sub_env = { engine = env.engine, name_space = ""reduce_english_filter"" }
    if m.init then m.init(env.sub_env) end
    env.mod = m
    env.map = m.map
end

function M.tags_match(seg, env)
    return env.map ~= nil and env.map[env.engine.context.input] == true
end

function M.func(input, env)
    return env.mod.func(input, env.sub_env)
end

return M
");

            WriteLuaScriptUtf8Lf(Path.Combine(luaDir, "suite_search.lua"),
@"-- Managed by Rime Weasel OneClick Suite: fast tags_match wrapper for search.lua
-- Note: search.lua binds Memory and context notifiers whose C++ lifecycle requires the main lua_State,
-- so search.init(env) must run in M.init rather than lazily inside the per-translation coroutine M.func.
local M = {}

function M.init(env)
    local m = require(""search"")
    env.mod = m
    if m.init then m.init(env) end
    local cfg = env.engine.schema.config
    local ns = (env.name_space or """"):gsub(""^%*"", """")
    local sk = cfg:get_string(""key_binder/search"")
    if not sk or sk == """" then sk = cfg:get_string(ns .. ""/key"") end
    if not sk or sk == """" then sk = cfg:get_string(""search/key"") end
    if not sk or sk == """" then sk = ""`"" end
    env.suite_search_key = sk
end

function M.tags_match(seg, env)
    if not env.engine.context.input:find(env.suite_search_key, 1, true) then
        return false
    end
    if env.mod and env.mod.tags_match then
        return env.mod.tags_match(seg, env)
    end
    return seg:has_tag(""abc"")
end

function M.func(input, env)
    return env.mod.func(input, env)
end

function M.fini(env)
    if env.mod and env.mod.fini then
        env.mod.fini(env)
    end
end

return M
");

            WriteLuaScriptUtf8Lf(Path.Combine(luaDir, "suite_emoji_demote.lua"),
@"-- Managed by Rime Weasel OneClick Suite: smart page-tail demotion for simplifier@emoji candidates
local M = {}

function M.init(env)
    local cfg = env.engine.schema.config
    local ps = cfg:get_int(""menu/page_size"") or 5
    if ps < 3 then ps = 3 end
    env.page_size = ps
end

function M.tags_match(seg, env)
    if not seg:has_tag(""abc"") then return false end
    return env.engine.context:get_option(""emoji"") == true
end

function M.func(input, env)
    local ps = env.page_size or 5
    local slot_limit = ps - 1
    if slot_limit < 2 then slot_limit = 2 end
    local scan_budget = ps * 4

    local full_emojis = {}
    local partial_emojis = {}
    local normal_count = 0
    local first_end = -1
    local in_full_group = true
    local flushed_full = false
    local scanned = 0

    for cand in input:iter() do
        scanned = scanned + 1
        local is_emoji = (cand.type == ""simplified"")
        if first_end < 0 and not is_emoji then
            first_end = cand._end
        end
        if in_full_group and first_end >= 0 and cand._end < first_end then
            in_full_group = false
            flushed_full = true
            for _, ec in ipairs(full_emojis) do
                yield(ec)
                normal_count = normal_count + 1
            end
            full_emojis = {}
        end
        if is_emoji then
            if in_full_group then
                table.insert(full_emojis, cand)
            else
                table.insert(partial_emojis, cand)
            end
        else
            yield(cand)
            normal_count = normal_count + 1
            if normal_count >= slot_limit or scanned >= scan_budget then
                break
            end
        end
    end

    if not flushed_full then
        for _, ec in ipairs(full_emojis) do
            yield(ec)
        end
    end
    for _, ec in ipairs(partial_emojis) do
        yield(ec)
    end
    for cand in input:iter() do
        yield(cand)
    end
end

return M
");
        }

        private static void WriteLuaScriptUtf8Lf(string path, string content)
        {
            string normalized = (content ?? "").Replace("\r\n", "\n");
            File.WriteAllText(path, normalized, Utf8NoBom);
        }
    }
}
