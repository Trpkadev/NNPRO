using System.Buffers.Binary;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using Backend.Configuration;
using Backend.Services.Collaborators.Interfaces;
using Microsoft.Extensions.Options;

namespace Backend.Services.Collaborators;

public sealed class QuizShuffler(IOptions<JwtOptions> jwtOptions) : IQuizShuffler {
    private readonly byte[] _shuffleKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(jwtOptions.Value.SecretKey), 32, null, [.. "quiz-shuffler-v1"u8]);

    public IQueryable<T> OrderQuestions<T>(IQueryable<T> query, Expression<Func<T, uint>> idSelector, uint shuffleKey) => OrderQuestions(query, idSelector.Compile(), shuffleKey).AsQueryable();

    public IReadOnlyList<T> OrderQuestions<T>(IEnumerable<T> items, Func<T, uint> idSelector, uint shuffleKey) => ShuffleCore(items, idSelector, $"q:{shuffleKey}");

    public IQueryable<T> OrderOptions<T>(IQueryable<T> query, Expression<Func<T, uint>> idSelector, uint shuffleKey, uint questionId) => OrderOptions(query, idSelector.Compile(), shuffleKey, questionId).AsQueryable();

    public IReadOnlyList<T> OrderOptions<T>(IEnumerable<T> items, Func<T, uint> idSelector, uint shuffleKey, uint questionId) => ShuffleCore(items, idSelector, $"o:{shuffleKey}:{questionId}");

    private T[] ShuffleCore<T>(IEnumerable<T> items, Func<T, uint> idSelector, string context)
    {
        T[] array = [.. items.OrderBy(idSelector)];
        if (array.Length <= 1)
            return array;

        using HmacPrng prng = new(_shuffleKey, context);
        for (int i = array.Length - 1; i > 0; i--)
        {
            int j = prng.NextInt32(i + 1);
            (array[i], array[j]) = (array[j], array[i]);
        }

        return array;
    }

    private sealed class HmacPrng(byte[] key, string context) : IDisposable {
        private readonly byte[] _block = new byte[32];
        private readonly byte[] _seed = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(context));
        private uint _counter;
        private int _offset = 32;

        public void Dispose() => CryptographicOperations.ZeroMemory(_seed);

        public int NextInt32(int maxExclusive)
        {
            uint bound = (uint)maxExclusive;
            uint threshold = (uint)-(int)bound % bound;

            while (true)
            {
                uint sample = NextUInt32();
                if (sample >= threshold)
                    return (int)(sample % bound);
            }
        }

        private uint NextUInt32()
        {
            if (_offset >= _block.Length)
            {
                Span<byte> counterBytes = stackalloc byte[4];
                BinaryPrimitives.WriteUInt32BigEndian(counterBytes, _counter++);
                HMACSHA256.HashData(_seed, counterBytes, _block);
                _offset = 0;
            }

            uint value = BinaryPrimitives.ReadUInt32BigEndian(_block.AsSpan(_offset, 4));
            _offset += 4;
            return value;
        }
    }
}