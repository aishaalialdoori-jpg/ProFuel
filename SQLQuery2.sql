UPDATE pi SET pi.ImageUrl = '/images/products/' + p.Slug + '.png'
FROM ProductImages pi INNER JOIN Products p ON p.Id = pi.ProductId;