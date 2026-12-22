// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace RulesEngine.HelperFunctions
{
    /// <summary>
    /// Configures the size of the engine's internal caches.
    /// </summary>
    public class MemCacheConfig {
        /// <summary>
        /// Gets or sets the maximum number of entries in each cache. The default is 1000. A value of zero or less
        /// disables the compiled-expression cache. Entries do not expire by time.
        /// </summary>
        public int SizeLimit { get; set; } = 1000;
    }


    internal class MemCache<TKey>
    {
        private readonly MemCacheConfig _config;
        private ConcurrentDictionary<TKey, (object value, DateTimeOffset expiry)> _cacheDictionary;
        private ConcurrentQueue<(TKey key, DateTimeOffset expiry)> _cacheEvictionQueue;

        public MemCache(MemCacheConfig config)
        {
            if(config == null)
            {
                config = new MemCacheConfig();
            }
            _config = config;
            _cacheDictionary = new ConcurrentDictionary<TKey, (object value, DateTimeOffset expiry)>();
            _cacheEvictionQueue = new ConcurrentQueue<(TKey key, DateTimeOffset expiry)>();
        }

        public bool TryGetValue<T>(TKey key,out T value)
        {
            value = default;
            if (_cacheDictionary.TryGetValue(key, out var cacheItem))
            {
                if(cacheItem.expiry < DateTimeOffset.UtcNow)
                {
                    _cacheDictionary.TryRemove(key, out _);
                    return false;
                }
                else
                {
                    value = (T)cacheItem.value;
                    return true;
                }   
            }
            return false;
           
        }


        public T Get<T>(TKey key)
        {
            TryGetValue<T>(key, out var value);
            return value;
        }


        /// <summary>
        /// Returns all known keys. May return keys for expired data as well
        /// </summary>
        /// <returns></returns>
        public IEnumerable<TKey> GetKeys()
        {
            return _cacheDictionary.Keys;
        }

        public T GetOrCreate<T>(TKey key, Func<T> createFn, DateTimeOffset? expiry = null)
        {
            if(!TryGetValue<T>(key,out var value))
            {
                value = createFn();
                return Set<T>(key,value,expiry);
            }
            return value;
        }

        public T Set<T>(TKey key, T value, DateTimeOffset? expiry = null)
        {
            var fixedExpiry = expiry ?? DateTimeOffset.MaxValue;

            while (_cacheDictionary.Count > _config.SizeLimit)
            {
                if (_cacheEvictionQueue.IsEmpty)
                {
                    _cacheDictionary.Clear();
                }
                if(_cacheEvictionQueue.TryDequeue(out var result)
                    && _cacheDictionary.TryGetValue(result.key,out var dictionaryValue)
                    &&  dictionaryValue.expiry == result.expiry)
                {   
                    _cacheDictionary.TryRemove(result.key, out _);
                }
                
            }

            _cacheDictionary.AddOrUpdate(key, (value, fixedExpiry), (k, v) => (value, fixedExpiry));
            _cacheEvictionQueue.Enqueue((key, fixedExpiry));
            return value;
        }

        public void Remove(TKey key)
        {
            _cacheDictionary.TryRemove(key, out _);
        }

        public void Clear()
        {
            _cacheDictionary.Clear();
            _cacheEvictionQueue =  new ConcurrentQueue<(TKey key, DateTimeOffset expiry)>();
        }
    }

    /// <summary>
    /// A <see cref="MemCache{TKey}"/> with text as keys.
    /// </summary>
    internal class MemCache : MemCache<string>
    {
        public MemCache(MemCacheConfig config) : base(config)
        {
        }
    }
}
