-- EVAL <script> 1 <stream> <UTF-8 JSON payload>
-- Trusted publishers validate JSON against existing schema before calling.
-- Atomic admission; cap includes unread, pending and unremoved terminal records.
local caps = { ['jobs:generation']=64, ['jobs:files']=64, ['jobs:indexing']=512 }
if #KEYS ~= 1 or #ARGV ~= 1 then return redis.error_reply('INVALID_QUEUE_ARGUMENTS') end
local key = KEYS[1]
local cap = caps[key]
if not cap then return redis.error_reply('INVALID_QUEUE') end
if #ARGV[1] == 0 or #ARGV[1] > 4096 then return redis.error_reply('INVALID_QUEUE_PAYLOAD_SIZE') end
if redis.call('XLEN',key) >= cap then return redis.error_reply('QUEUE_FULL') end
local id = redis.call('XADD',key,'NOMKSTREAM','*','payload',ARGV[1])
if not id then return redis.error_reply('QUEUE_UNAVAILABLE') end
return id
