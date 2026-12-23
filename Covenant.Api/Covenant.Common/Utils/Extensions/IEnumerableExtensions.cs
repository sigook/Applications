using Covenant.Common.Models;
using System.Linq.Expressions;

namespace Covenant.Common.Utils.Extensions;

public static class IEnumerableExtensions
{
    extension<TEntity>(IQueryable<TEntity> query)
    {
        public IOrderedQueryable<TEntity> AddOrderBy<T, TFilter>(TFilter filter, Expression<Func<TEntity, T>> expression)
            where TFilter : Pagination =>
            filter.IsDescending ? query.OrderByDescending(expression) : query.OrderBy(expression);
    }
}
